#!/bin/sh
set -eu
cd "$(dirname "$0")"
assets=FootVers/Assets.xcassets
cp ../../../frontend/static/footvers/icon-1024.png "$assets/AppIcon.appiconset/Icon.png"
cp ../../../frontend/static/footvers/logo-512.png "$assets/FootVersLogo.imageset/Logo.png"
cp ../../../frontend/static/os/crest-192.png "$assets/Crest.imageset/Crest.png"
cp ../../../frontend/static/footvers/loader.png "$assets/LoaderPoster.imageset/Loader.png"
cp ../../../frontend/static/footvers/loader.gif FootVers/loader.gif
xcodegen generate --spec project.yml
