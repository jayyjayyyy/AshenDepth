#!/usr/bin/env bash
# Stops a build that Android would refuse to install over the one already on people's phones.
# That needs three things to stay the same or go up: the app's id, its signing key, its version code.
#   bash tools/check-apk.sh AshenDepths.apk
set -euo pipefail
APP_ID=com.jayyjayyyy.ashendepths
# Fingerprint of the key every published build has been signed with. Changing it means every player
# has to uninstall first and loses their save (see "Signing key" in the README).
KEY=18a2fad75d5676d649d0271725614f84f1583409b4d6e926b7eb048cbafb9a30

tools=$(ls -d "$ANDROID_HOME"/build-tools/* | sort -V | tail -1)
about=$("$tools/aapt2" dump badging "$1")
id=$(sed -n "s/^package: name='\([^']*\)'.*/\1/p" <<< "$about")
code=$(sed -n "s/.*versionCode='\([0-9]*\)'.*/\1/p" <<< "$about")
keys=$("$tools/apksigner" verify --print-certs "$1" | sed -n 's/.*certificate SHA-256 digest: //p' | sort -u)

echo "id $id, version code $code, key $keys"
bad() { echo "::error::$1 This APK would not install over the last one."; exit 1; }
[ "$id" = "$APP_ID" ] || bad "The app id changed to '$id'."
[ "$keys" = "$KEY" ] || bad "The signing key changed."
[ "${code:-0}" -gt 1000 ] || bad "The version code '$code' is too low."
echo "Installs over the last one."
