#!/bin/bash
# This is a new root, separate from the builder and its development tools.
set -euo pipefail
case "${1:?expected web or postgres}" in
  web) packages=(nodejs24 nodejs24-bin nodejs24-full-i18n) ;;
  postgres) packages=(coreutils-single glibc-common grep gawk sed findutils gzip xz zstd
    libicu libxml2 libxslt libuuid readline libzstd lz4-libs zlib-ng-compat liburing) ;;
  *) exit 2 ;;
esac
dnf -y --installroot=/runtime --use-host-config --setopt=gpgcheck=1 \
    --setopt=install_weak_deps=False --setopt=tsflags=nodocs install \
    hummingbird-release ca-certificates bash glibc-langpack-en tzdata "openssl-libs >= 1:3.5.10-0.2.hum1" "${packages[@]}"
version=$(rpm --root /runtime -q --qf '%{EPOCHNUM}:%{VERSION}-%{RELEASE}' openssl-libs)
test "$(rpm --eval "%{lua:print(rpm.vercmp('$version','1:3.5.10-0.2.hum1'))}")" -ge 0
rpm --root /runtime -qa | sort
for package in busybox krb5-libs cyrus-sasl-lib nodejs24-npm nodejs24-npm-bin; do
    if rpm --root /runtime -q "$package"; then exit 1; fi
done
mkdir -p /runtime/tmp
chmod 1777 /runtime/tmp
test -s /runtime/usr/lib/os-release
test -s /runtime/usr/lib/sysimage/rpm/rpmdb.sqlite
