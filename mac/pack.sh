#!/bin/sh
# Turns the .app that Unity built on Windows into the two files of a release. Runs on a Mac (GitHub Actions).
# pack.sh <folder with "Mine Your Business.app"> <folder for the results>
# MineYourBusiness-mac.dmg is what a player downloads, MineYourBusiness-mac.zip is what UPDATE in the game downloads.
set -eu
app="$1/Mine Your Business.app"; mkdir -p "$2"; out=$(cd "$2" && pwd)
# Windows keeps no right to run, and Apple silicon starts nothing without a signature.
chmod +x "$app/Contents/MacOS/"*
xattr -cr "$app"
# "-" is a signature without an Apple account: the game runs, but the player has to allow it once in the system settings.
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
/usr/libexec/PlistBuddy -c "Print :CFBundleIdentifier" -c "Print :CFBundleShortVersionString" -c "Print :NSMicrophoneUsageDescription" "$app/Contents/Info.plist"
lipo -archs "$app/Contents/MacOS/"*
rm -f "$out/MineYourBusiness-mac.zip" "$out/MineYourBusiness-mac.dmg"
ditto -c -k --keepParent "$app" "$out/MineYourBusiness-mac.zip"
stage=$(mktemp -d); ditto "$app" "$stage/Mine Your Business.app"; ln -s /Applications "$stage/Applications"
hdiutil create -quiet -volname "Mine Your Business" -srcfolder "$stage" -format UDZO "$out/MineYourBusiness-mac.dmg"
ls -l "$out"; shasum -a 256 "$out"/*
