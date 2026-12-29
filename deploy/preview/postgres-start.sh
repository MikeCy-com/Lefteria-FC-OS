#!/bin/sh
# The official image uses a different subdirectory for each PostgreSQL major.
# Inspect the mount before its entrypoint can initialize another cluster.
set -eu

refuse() {
    echo 'Preview PostgreSQL volume or runtime mismatch. Check the mount and backup before starting.' >&2
    exit 1
}

[ "${PG_MAJOR:-}" = 18 ] || refuse
case "${PGDATA:-}" in
    /*/18/docker) root=${PGDATA%/18/docker} ;;
    *) refuse ;;
esac

# Accept a fresh volume, including directories precreated by the image.
# Reject other majors, legacy flat clusters, broken links and hidden files.
for dir in "$root" "$root/18" "$PGDATA"; do
    [ ! -L "$dir" ] || refuse
    if [ "$dir" != "$root" ] && [ ! -e "$dir" ]; then break; fi
    [ -d "$dir" ] && [ -r "$dir" ] && [ -x "$dir" ] || refuse
    if [ "$dir" = "$PGDATA" ] && [ -e "$dir/PG_VERSION" ]; then
        version="$dir/PG_VERSION"
        [ -f "$version" ] && [ ! -L "$version" ] && [ -r "$version" ] || refuse
        major=$(cat "$version") || refuse
        [ "$major" = "$PG_MAJOR" ] || refuse
        break
    fi
    for item in "$dir"/* "$dir"/.[!.]* "$dir"/..?*; do
        [ ! -L "$item" ] || refuse
        [ -e "$item" ] || continue
        [ "$item" = "$root/18" ] || [ "$item" = "$PGDATA" ] || refuse
    done
done
exec docker-entrypoint.sh "$@"
