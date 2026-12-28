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

using System;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;
using Google.Android.Material.Dialog;
using KeePassLib.Serialization;
using KeePassLib.Utility;
using keepass2android.Io;
using keepass2android.Utils;
using keepass2android;

namespace keepass2android
{
  [Activity(Label = "", Theme = "@style/Kp2aTheme_BlueActionBar")]
  public class SelectStorageLocationActivity : SelectStorageLocationActivityBase, IDialogInterfaceOnDismissListener
  {
    private ActivityDesign _design;

    private const string BundleKeySelectedIoc = "BundleKeySelectedIoc";
    private const string BundleKeyPendingDocumentUri = "BundleKeyPendingDocumentUri";
    private const string BundleKeyPendingRequestCode = "BundleKeyPendingRequestCode";
    private const string BundleKeyFolderPickerOpen = "BundleKeyFolderPickerOpen";

    //document which was selected but is not processed yet because we are asking for access to its folder
    private Android.Net.Uri _pendingDocumentUri;
    private int _pendingRequestCode;
    private bool _folderPickerOpen;
    private Dialog _treeAccessDialog;


    public const string ExtraKeyWritableRequirements = "EXTRA_KEY_WRITABLE_REQUIREMENTS";

    public SelectStorageLocationActivity() : base(App.Kp2a)
    {
      _design = new ActivityDesign(this);
    }

    protected override void OnCreate(Bundle bundle)
    {
      _design.ApplyTheme();
      base.OnCreate(bundle);




      Kp2aLog.Log("SelectStorageLocationActivity.OnCreate");


      if (IsStorageSelectionForSave)
      {
        throw new Exception("save is not yet implemented. In StartSelectFile, no handler for onCreate is passed.");
      }

      bool allowThirdPartyGet = Intent.GetBooleanExtra(FileStorageSelectionActivity.AllowThirdPartyAppGet, false);
      bool allowThirdPartySend = Intent.GetBooleanExtra(FileStorageSelectionActivity.AllowThirdPartyAppSend, false);

      bool isRecreated = false;
      if (bundle == null)
        State = new Bundle();
      else
      {
        State = (Bundle)bundle.Clone();
        var selectedIocString = bundle.GetString(BundleKeySelectedIoc, null);
        if (selectedIocString != null)
          _selectedIoc = IOConnectionInfo.UnserializeFromString(selectedIocString);
        isRecreated = true;

        var pendingUri = bundle.GetString(BundleKeyPendingDocumentUri, null);
        if (pendingUri != null)
        {
          _pendingDocumentUri = Android.Net.Uri.Parse(pendingUri);
          _pendingRequestCode = bundle.GetInt(BundleKeyPendingRequestCode);
          _folderPickerOpen = bundle.GetBoolean(BundleKeyFolderPickerOpen);
          //the dialog is gone after re-creation. If the folder picker is open, we wait for its result instead.
          if (!_folderPickerOpen)
            ShowTreeAccessDialog();
        }
      }

      //todo: handle orientation change while dialog is shown

      if (!isRecreated)
      {
        StartFileStorageSelection(RequestCodeFileStorageSelectionForPrimarySelect, allowThirdPartyGet, allowThirdPartySend);
      }


    }

    protected Bundle State { get; set; }

    protected override void OnContentDocumentSelected(Android.Net.Uri documentUri, int requestCode)
    {
      if (!FileSelectHelper.IsTreeAccessOfferNeeded(this, documentUri))
      {
        base.OnContentDocumentSelected(documentUri, requestCode);
        return;
      }
      _pendingDocumentUri = documentUri;
      _pendingRequestCode = requestCode;
      ShowTreeAccessDialog();
    }

    private void ShowTreeAccessDialog()
    {
      _treeAccessDialog = FileSelectHelper.ShowTreeAccessOffer(this, _pendingDocumentUri,
          onGrant: () =>
          {
            _folderPickerOpen = true;
            try
            {
              FileSelectHelper.LaunchContainingFolderPicker(this);
            }
            catch (ActivityNotFoundException e)
            {
              Kp2aLog.Log(e.ToString());
              ContinueWithPendingDocument();
            }
          },
          onNotNow: ContinueWithPendingDocument,
          onCancel: ContinueWithPendingDocument);
    }

    private void ContinueWithPendingDocument()
    {
      var documentUri = _pendingDocumentUri;
      _pendingDocumentUri = null;
      _folderPickerOpen = false;
      if (documentUri != null)
        base.OnContentDocumentSelected(documentUri, _pendingRequestCode);
    }

    protected override void OnDestroy()
    {
      _treeAccessDialog?.Dismiss();
      base.OnDestroy();
    }

    protected override void ShowErrorToast(string text)
    {
      App.Kp2a.ShowMessage(this, text, MessageSeverity.Error);
    }

    protected override void ShowInvalidSchemeMessage(string dataString)
    {
      App.Kp2a.ShowMessage(this, Resources.GetString(Resource.String.unknown_uri_scheme, new Java.Lang.Object[] { dataString }),
                                      MessageSeverity.Error);
    }

    protected override string IntentToFilename(Intent data)
    {
      return Util.IntentToFilename(data, this);
    }

    protected override void SetIoConnectionFromIntent(IOConnectionInfo ioc, Intent data)
    {
      Util.SetIoConnectionFromIntent(ioc, data);
    }

    protected override Result ExitFileStorageSelectionOk
    {
      get { return KeePass.ExitFileStorageSelectionOk; }
    }

    protected override void StartSelectFile(bool isForSave, int browseRequestCode, string protocolId)
    {
      FileSelectHelper fileSelectHelper = new FileSelectHelper(this, isForSave, true, browseRequestCode);
      fileSelectHelper.OnOpen += (sender, ioc) =>
      {
        IocSelected(ioc, browseRequestCode);
      };
      fileSelectHelper.OnCancel += (sender, args) =>
      {
        ReturnCancel();
      };

      App.Kp2a.GetFileStorage(protocolId).StartSelectFile(new FileStorageSetupInitiatorActivity(this,
                                                                                                            OnActivityResult,
                                                                                                            s => fileSelectHelper.PerformManualFileSelect(s)
                                                                          ), isForSave, browseRequestCode, protocolId);
    }

    protected override void ShowAndroidBrowseDialog(int requestCode, bool isForSave, bool tryGetPermanentAccess)
    {
      Util.ShowBrowseDialog(this, requestCode, isForSave, tryGetPermanentAccess);
    }

    protected override bool IsStorageSelectionForSave
    {
      get { return Intent.GetBooleanExtra(FileStorageSetupDefs.ExtraIsForSave, false); }
    }


    protected override void OnSaveInstanceState(Bundle outState)
    {
      base.OnSaveInstanceState(outState);

      outState.PutAll(State);
      if (_selectedIoc != null)
        outState.PutString(BundleKeySelectedIoc, IOConnectionInfo.SerializeToString(_selectedIoc));
      //outState may contain entries of an earlier selection, which were copied from State
      if (_pendingDocumentUri == null)
        outState.Remove(BundleKeyPendingDocumentUri);
      else
      {
        outState.PutString(BundleKeyPendingDocumentUri, _pendingDocumentUri.ToString());
        outState.PutInt(BundleKeyPendingRequestCode, _pendingRequestCode);
        outState.PutBoolean(BundleKeyFolderPickerOpen, _folderPickerOpen);
      }
    }

    protected override void OnResume()
    {
      base.OnResume();
      _design.ReapplyTheme();
    }


    protected override void ReturnCancel()
    {
      SetResult(Result.Canceled);
      Finish();
    }

    protected override void ReturnOk(IOConnectionInfo ioc)
    {
      Intent intent = new Intent();
      Util.PutIoConnectionToIntent(ioc, intent);
      SetResult(Result.Ok, intent);
      Finish();
    }

    protected override void ShowAlertDialog(string message, EventHandler<DialogClickEventArgs> onOk, EventHandler<DialogClickEventArgs> onCancel)
    {
      new
              MaterialAlertDialogBuilder(this)
              .SetPositiveButton(Android.Resource.String.Ok, onOk)
              .SetMessage(message)
              .SetCancelable(false)
              .SetNegativeButton(Android.Resource.String.Cancel, onCancel)
              .Create()
              .Show();

    }

    protected override WritableRequirements RequestedWritableRequirements
    {
      get { return (WritableRequirements)Intent.GetIntExtra(ExtraKeyWritableRequirements, (int)WritableRequirements.ReadOnly); }
    }



    protected override void PerformCopy(Func<Action> copyAndReturnPostExecute)
    {

      new SimpleLoadingDialog(this, GetString(Resource.String.CopyingFile), false,
                            copyAndReturnPostExecute
          ).Execute();
    }

    protected override void StartFileStorageSelection(int requestCode, bool allowThirdPartyGet,
                                                      bool allowThirdPartySend)
    {
#if !EXCLUDE_FILECHOOSER

      Intent intent = new Intent(this, typeof(FileStorageSelectionActivity));
      intent.PutExtra(FileStorageSelectionActivity.AllowThirdPartyAppGet, allowThirdPartyGet);
      intent.PutExtra(FileStorageSelectionActivity.AllowThirdPartyAppSend, allowThirdPartySend);

      StartActivityForResult(intent, requestCode);
#else
			App.Kp2a.ShowMessage(this, "File chooser is excluded!",  MessageSeverity.Error);
#endif
    }

    protected override void StartFileChooser(string defaultPath, int requestCode, bool forSave)
    {
      new FileSelectHelper(this, forSave, true, requestCode).StartFileChooser(defaultPath);
    }



    public void OnDismiss(IDialogInterface dialog)
    {
      //			ReturnCancel();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
    {
      Kp2aLog.Log("onAR");
      if (requestCode == FileSelectHelper.RequestCodeSelectContainingFolder)
      {
        FileSelectHelper.HandleSelectContainingFolderResult(this, _pendingDocumentUri, resultCode, data);
        //continue with the selected file, also if the user did not grant folder access
        ContinueWithPendingDocument();
        return;
      }
      base.OnActivityResult(requestCode, resultCode, data);
    }

  }


}