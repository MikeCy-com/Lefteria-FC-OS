#!/bin/sh
# Build the two TLS consumers from verified packages in a fresh Alpine root.
# No compiler, signing private key or bootstrap libraries enter the final image.
set -eu
case "$1" in
  web) set -- /binsh.apk nodejs icu-data-full ;;
  postgres)
    # Retain exactly the shared-library and tool requirements of the official build.
    deps=$(awk '/^P:\.postgresql-rundeps$/{pkg=1} pkg && /^D:/{sub(/^D:/,""); print; exit}' /lib/apk/db/installed)
    test -n "$deps"
    set -- /binsh.apk $deps coreutils findutils gawk grep sed musl-utils gzip xz
    ;;
  *) exit 2 ;;
esac

# This maintenance snapshot includes the upstream CVE-2026-120664 fix
# 7b8b76968ed09e0d9b9e4a920f269c4b639953f9. It is not a final 3.5.11 release.
revision=d8bc5774fce554117ab17c6ed319b99b86d82bcb
apk add --no-cache build-base perl linux-headers openssl curl
curl --proto '=https' --fail --retry 3 --silent --show-error \
  "https://codeload.github.com/openssl/openssl/tar.gz/$revision" -o /openssl.tgz
mkdir /src
cd /src
echo 'a1309a4dc61bd39ae7f442ac5fe985d7e10bf0f86d7b1cf0262f73259f311d03  /openssl.tgz' | sha256sum -c -
tar -xzf /openssl.tgz --strip-components=1
./Configure shared --prefix=/usr --openssldir=/etc/ssl --libdir=lib
make -s -j2 build_libs
make -s -j2 test TESTS='test_x509 test_verify'
mkdir -p /pkg/usr/lib /pkg/usr/share/licenses/openssl /pkg/etc/ssl
install -m 755 libssl.so.3 libcrypto.so.3 /pkg/usr/lib/
install -m 644 LICENSE.txt /pkg/usr/share/licenses/openssl/
install -m 644 apps/openssl.cnf /pkg/etc/ssl/
echo "$revision" > /pkg/usr/share/licenses/openssl/revision
LD_LIBRARY_PATH=/pkg/usr/lib openssl version | grep -F '3.5.11-dev'
mkdir -p /rootfs/etc/apk
cp -r /etc/apk/keys /etc/apk/repositories /rootfs/etc/apk/

# One ephemeral package-signing key for these two local packages. Keep
# signature verification enabled for both local and Alpine repositories.
openssl genrsa -out /tmp/build.rsa 2048
openssl rsa -in /tmp/build.rsa -pubout -out /rootfs/etc/apk/keys/build.rsa.pub
apk mkpkg --files /pkg --info name:openssl --info version:3.5.11_pre20261228-r0 \
  --info arch:$(apk --print-arch) --info license:Apache-2.0 \
  --info url:https://github.com/openssl/openssl/commit/$revision \
  --info "description:Upstream OpenSSL 3.5 shared libraries at $revision" \
  --info "provides:so:libssl.so.3=3 so:libcrypto.so.3=3" \
  --info "depends:musl" --sign-key /tmp/build.rsa --output /openssl.apk
mkdir -p /sh/bin
ln -s bash /sh/bin/sh
apk mkpkg --files /sh --info name:lefteria-binsh --info version:1-r0 \
  --info arch:noarch --info license:MIT --info provides:/bin/sh --info depends:bash \
  --sign-key /tmp/build.rsa --output /binsh.apk
rm /tmp/build.rsa
apk --root /rootfs --initdb --no-scripts --no-cache add \
  alpine-release alpine-baselayout-data ca-certificates-bundle tzdata \
  /openssl.apk "$@" '!busybox' '!libcrypto3' '!libssl3'
mkdir -p /rootfs/tmp /rootfs/run /rootfs/var
chmod 1777 /rootfs/tmp
ln -s ../run /rootfs/var/run
cp /etc/passwd /etc/group /rootfs/etc/
cmp /pkg/usr/lib/libcrypto.so.3 /rootfs/usr/lib/libcrypto.so.3
cmp /pkg/usr/lib/libssl.so.3 /rootfs/usr/lib/libssl.so.3
test ! -e /rootfs/bin/busybox
test -x /rootfs/bin/bash
test -s /rootfs/etc/ssl/certs/ca-certificates.crt