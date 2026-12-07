/*
 * Copyright 2010 Brian Pellin.
 *     
 * This file is part of KeePassDroid.
 *
 *  KeePassDroid is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU General Public License as published by
 *  the Free Software Foundation, either version 2 of the License, or
 *  (at your option) any later version.
 *
 *  KeePassDroid is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU General Public License for more details.
 *
 *  You should have received a copy of the GNU General Public License
 *  along with KeePassDroid.  If not, see <http://www.gnu.org/licenses/>.
 *
 */
package com.keepassdroid.crypto;

import java.security.Provider;

public class BouncyCastleProvider extends Provider {
	/**
	 * 
	 */
	private static final long serialVersionUID = -6705090615178002994L;

	public BouncyCastleProvider() {
		super("BouncyCastleProvider", 1.0, "");

		// Twofish implementation from bcprov (org.bouncycastle:bcprov-jdk18on). Registered only in this
		// private provider instance, not via Security.addProvider(), so it cannot clash with Android's
		// built-in "BC" provider and AES requests still go to the platform/native providers.
		put("Cipher.TWOFISH", org.bouncycastle.jcajce.provider.symmetric.Twofish.ECB.class.getName());
	}

}
