// This file is part of Keepass2Android, Copyright 2025 Philipp Crocoll.
//
//   Keepass2Android is free software: you can redistribute it and/or modify
//   it under the terms of the GNU General Public License as published by
//   the Free Software Foundation, either version 3 of the License, or
//   (at your option) any later version.
//
//   Keepass2Android is distributed in the hope that it will be useful,
//   but WITHOUT ANY WARRANTY; without even the implied warranty of
//   MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//   GNU General Public License for more details.
//
//   You should have received a copy of the GNU General Public License
//   along with Keepass2Android.  If not, see <http://www.gnu.org/licenses/>.

using Android.Content;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;

namespace keepass2android.views;

/// <summary>
/// Shows the progress of background operations (e.g. background sync) without making the content jump:
/// - short operations (less than SlimDelay) show nothing at all
/// - after SlimDelay, a slim progress line (Resource.Id.background_ops_slim, defined in the activity
///   layout as an overlay over the content) is shown. It does not take any layout space.
/// - after ExpandDelay or if user interaction is required, this container (banner with message and
///   cancel button) is shown. It takes layout space, i.e. the content moves down.
/// Once visible, the indicator stays visible for at least MinVisibleDuration to avoid flashing.
/// All state is only accessed on the UI thread.
/// </summary>
public class BackgroundOperationContainer : LinearLayout, IProgressUi, IProgressUiWithStartTime
{
  private static readonly TimeSpan SlimDelay = TimeSpan.FromMilliseconds(500);
  private static readonly TimeSpan ExpandDelay = TimeSpan.FromSeconds(5);
  private static readonly TimeSpan MinVisibleDuration = TimeSpan.FromMilliseconds(500);

  private enum DisplayState
  {
    Hidden,
    Slim,
    Expanded
  }

  private DisplayState _displayState = DisplayState.Hidden;
  private DateTime _visibleSinceUtc;
  private bool _operationActive;
  private DateTime? _pendingOperationStartUtc;
  //incremented on every Show/Hide to invalidate callbacks which were scheduled before
  private int _generation;
  private View? _slimIndicator;

  protected BackgroundOperationContainer(IntPtr javaReference, JniHandleOwnership transfer) : base(
      javaReference, transfer)
  {
  }

  public BackgroundOperationContainer(Context context) : base(context)
  {
  }

  public BackgroundOperationContainer(Context context, IAttributeSet attrs) : base(context, attrs)
  {
    Initialize(attrs);
  }

  public BackgroundOperationContainer(Context context, IAttributeSet attrs, int defStyle) : base(context,
      attrs, defStyle)
  {
    Initialize(attrs);
  }

  private void Initialize(IAttributeSet attrs)
  {

    LayoutInflater inflater = (LayoutInflater)Context.GetSystemService(Context.LayoutInflaterService);
    inflater.Inflate(Resource.Layout.background_operation_container, this);

    FindViewById(Resource.Id.cancel_background).Click += (obj, args) =>
    {
      App.Kp2a.CancelBackgroundOperations();
    };
  }

  /// <summary>
  /// The slim indicator lives outside of this view (as overlay over the content), so look it up in the view hierarchy.
  /// </summary>
  private View? SlimIndicator => _slimIndicator ??= RootView?.FindViewById(Resource.Id.background_ops_slim);

  public void SetOperationStartTime(DateTime startTimeUtc)
  {
    App.Kp2a.UiThreadHandler.Post(() => { _pendingOperationStartUtc = startTimeUtc; });
  }

  public void Show()
  {
    App.Kp2a.UiThreadHandler.Post(() =>
    {
      DateTime startUtc = _pendingOperationStartUtc ?? DateTime.UtcNow;
      _pendingOperationStartUtc = null;

      if (!_operationActive && _displayState == DisplayState.Hidden)
      {
        FindViewById<TextView>(Resource.Id.background_ops_message)!.Visibility = ViewStates.Gone;
        FindViewById<TextView>(Resource.Id.background_ops_submessage)!.Visibility = ViewStates.Gone;
      }

      _operationActive = true;
      int generation = ++_generation;

      //if the operation has been running for a while already (e.g. we got the operation handed over
      //from another activity), continue at the corresponding stage instead of starting from scratch.
      TimeSpan elapsed = DateTime.UtcNow - startUtc;
      if (elapsed >= ExpandDelay)
      {
        SetDisplayState(DisplayState.Expanded);
        return;
      }
      if (elapsed >= SlimDelay)
      {
        SetDisplayState(DisplayState.Slim);
      }
      else
      {
        RunDelayed(SlimDelay - elapsed, generation, () => SetDisplayState(DisplayState.Slim));
      }
      RunDelayed(ExpandDelay - elapsed, generation, () => SetDisplayState(DisplayState.Expanded));
    });

  }

  public void Hide()
  {
    App.Kp2a.UiThreadHandler.Post(() =>
    {
      _operationActive = false;
      _pendingOperationStartUtc = null;
      int generation = ++_generation;

      TimeSpan visibleFor = DateTime.UtcNow - _visibleSinceUtc;
      if (_displayState != DisplayState.Hidden && visibleFor < MinVisibleDuration)
      {
        //avoid flashing: keep visible for a minimum duration. A Show() in the meantime cancels this.
        RunDelayed(MinVisibleDuration - visibleFor, generation, () => SetDisplayState(DisplayState.Hidden));
      }
      else
      {
        SetDisplayState(DisplayState.Hidden);
      }
    });
  }

  private void RunDelayed(TimeSpan delay, int generation, Action action)
  {
    App.Kp2a.UiThreadHandler.PostDelayed(() =>
    {
      if (generation == _generation)
      {
        action();
      }
    }, (long)Math.Max(0, delay.TotalMilliseconds));
  }

  private void SetDisplayState(DisplayState newState)
  {
    //never go back from expanded to slim while the operation is running: this would move the content again
    if (newState == DisplayState.Slim && _displayState == DisplayState.Expanded)
    {
      return;
    }

    if (_displayState == DisplayState.Hidden && newState != DisplayState.Hidden)
    {
      _visibleSinceUtc = DateTime.UtcNow;
    }
    _displayState = newState;

    var slimIndicator = SlimIndicator;
    if (slimIndicator != null)
    {
      slimIndicator.Visibility = newState == DisplayState.Slim ? ViewStates.Visible : ViewStates.Gone;
    }
    //if there is no slim indicator in the layout, fall back to showing the banner
    bool showBanner = newState == DisplayState.Expanded
                      || (newState == DisplayState.Slim && slimIndicator == null);
    Visibility = showBanner ? ViewStates.Visible : ViewStates.Gone;
  }

  public void UpdateMessage(string message)
  {
    App.Kp2a.UiThreadHandler.Post(() =>
    {
      TextView messageTextView = FindViewById<TextView>(Resource.Id.background_ops_message)!;
      if (string.IsNullOrEmpty(message))
      {
        messageTextView.Visibility = ViewStates.Gone;
      }
      else
      {
        messageTextView.Visibility = ViewStates.Visible;
        messageTextView.Text = message;
      }

      //the slim indicator shows no text, but screen readers should still be able to tell what's going on
      if (SlimIndicator != null)
      {
        SlimIndicator.ContentDescription = message;
      }
    });
  }

  public void UpdateSubMessage(string submessage)
  {
    App.Kp2a.UiThreadHandler.Post(() =>
    {
      TextView subMessageTextView = FindViewById<TextView>(Resource.Id.background_ops_submessage)!;
      if (string.IsNullOrEmpty(submessage))
      {
        subMessageTextView.Visibility = ViewStates.Gone;
      }
      else
      {
        subMessageTextView.Visibility = ViewStates.Visible;
        subMessageTextView.Text = submessage;
      }

      //the user must act: show the full banner immediately, even if the operation is short so far
      if (_operationActive && submessage == Context?.GetString(Resource.String.user_interaction_required))
      {
        SetDisplayState(DisplayState.Expanded);
      }
    });
  }
}
