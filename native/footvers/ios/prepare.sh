#!/bin/sh
set -eu
cd "$(dirname "$0")"
assets=FootVers/Assets.xcassets
cp ../../../frontend/static/footvers/icon-1024.png "$assets/AppIcon.appiconset/Icon.png"
cp ../../../frontend/static/os/crest-192.png "$assets/Crest.imageset/Crest.png"
xcodegen generate --spec project.yml
