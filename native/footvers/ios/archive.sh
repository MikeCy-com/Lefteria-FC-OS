#!/bin/sh
# Produce a local archive only. Do not upload or update developer portal settings.
set -eu
cd "$(dirname "$0")"
: "${FOOTVERS_HOST:?Set the FootVers app hostname}"
: "${FOOTVERS_ISSUER:?Set the issuing OS hostname}"
: "${FOOTVERS_APPLE_TEAM:?Set the Apple signing team}"
: "${FOOTVERS_BUILD:?Set a unique App Store Connect build number}"
: "${FOOTVERS_APP_STORE_ID:?Set the approved numeric FootVers App Store ID}"
sh prepare.sh
xcodebuild -project FootVers.xcodeproj -scheme FootVers -configuration Release \
  -destination 'generic/platform=iOS' -archivePath "$PWD/build/FootVers.xcarchive" \
  FOOTVERS_HOST="$FOOTVERS_HOST" FOOTVERS_ISSUER="$FOOTVERS_ISSUER" \
  FOOTVERS_APP_STORE_ID="$FOOTVERS_APP_STORE_ID" \
  DEVELOPMENT_TEAM="$FOOTVERS_APPLE_TEAM" CURRENT_PROJECT_VERSION="$FOOTVERS_BUILD" \
  MARKETING_VERSION="${FOOTVERS_VERSION:-1.0}" archive
