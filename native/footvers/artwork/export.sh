#!/bin/sh
# Regenerate only when the owner supplies new artwork. Normal builds use the checked-in exports.
set -eu
cd "$(dirname "$0")"
out=../../../frontend/static/footvers

for size in 180 192 512 1024; do
    magick emblem.webp -resize "${size}x${size}" -strip -depth 8 "PNG24:$out/icon-$size.png"
done
# Keep the farthest green fleck inside the web mask's 40% safe radius.
# The iOS app icon and Android adaptive foreground have their own sizing.
magick emblem.webp -resize 336x336 -gravity center -background black -extent 512x512 \
    -strip -depth 8 "PNG24:$out/icon-maskable-512.png"
magick logo.webp -resize 512x512 -strip -depth 8 "PNG24:$out/logo-512.png"

# Keep the original SVG URL usable in image tags without a second network request.
{
    printf '%s\n' '<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 1024 1024" role="img" aria-label="FootVers">'
    printf '%s' '  <image width="1024" height="1024" href="data:image/webp;base64,'
    base64 <emblem.webp | tr -d '\r\n'
    printf '%s\n' '"/>' '</svg>'
} >"$out/icon.svg"
