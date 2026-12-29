FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/LefteriaFc.Api/LefteriaFc.Api.csproj src/LefteriaFc.Api/
COPY src/LefteriaFc.Infrastructure/LefteriaFc.Infrastructure.csproj src/LefteriaFc.Infrastructure/
COPY src/LefteriaFc.Domain/LefteriaFc.Domain.csproj src/LefteriaFc.Domain/
COPY src/LefteriaFc.Application/LefteriaFc.Application.csproj src/LefteriaFc.Application/
COPY src/LefteriaFc.Api/packages.lock.json src/LefteriaFc.Api/
COPY src/LefteriaFc.Infrastructure/packages.lock.json src/LefteriaFc.Infrastructure/
COPY src/LefteriaFc.Domain/packages.lock.json src/LefteriaFc.Domain/
COPY src/LefteriaFc.Application/packages.lock.json src/LefteriaFc.Application/
RUN dotnet restore src/LefteriaFc.Api/LefteriaFc.Api.csproj --locked-mode
COPY src/ src/
COPY third-party/ third-party/
RUN dotnet publish src/LefteriaFc.Api/LefteriaFc.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# Explicit owner-tool target. BuildKit skips this branch for the default API
# image; no preview/Test host or fixed fixture OTP is included in either image.
FROM build AS import-build
COPY tools/LefteriaFc.RosterImport/ tools/LefteriaFc.RosterImport/
RUN dotnet restore tools/LefteriaFc.RosterImport/LefteriaFc.RosterImport.csproj --locked-mode
RUN dotnet publish tools/LefteriaFc.RosterImport/LefteriaFc.RosterImport.csproj \
    --configuration Release \
    --no-restore \
    --output /app/import \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0@sha256:5248d1fe87c7a74753b99db96a1509850cd22329285e614a2b58a21956ab785d AS roster-import
# Npgsql 10 probes the native GSSAPI provider on PostgreSQL connections.
# Microsoft .NET runtime images no longer guarantee this package is present.
# Use only Ubuntu-signed metadata and packages. If Canonical's archive
# is unreachable, use the fixed Linux Kernel Archives Ubuntu mirror.
# Keep HTTPS, the base image's keyrings and normal freshness verification.
RUN set -eu; \
    for source in /etc/apt/sources.list /etc/apt/sources.list.d/*.list /etc/apt/sources.list.d/*.sources; do \
      if [ -f "$source" ]; then \
        sed -i -e 's|http://archive.ubuntu.com/ubuntu|https://archive.ubuntu.com/ubuntu|g' \
          -e 's|http://security.ubuntu.com/ubuntu|https://security.ubuntu.com/ubuntu|g' "$source"; \
      fi; \
    done; \
    refresh() { apt-get -o Acquire::Retries=1 -o Acquire::http::Timeout=15 -o Acquire::https::Timeout=15 -o APT::Update::Error-Mode=any update; }; \
    download() { apt-get -o Acquire::Retries=1 -o Acquire::https::Timeout=15 install -y --download-only --no-install-recommends libgssapi-krb5-2; }; \
    if ! refresh || ! download; then \
      echo 'Primary Ubuntu package source unavailable; trying signed archive mirror'; \
      rm -rf /var/lib/apt/lists/*; \
      for source in /etc/apt/sources.list /etc/apt/sources.list.d/*.list /etc/apt/sources.list.d/*.sources; do \
        if [ -f "$source" ]; then \
          sed -i -e 's|https://archive.ubuntu.com/ubuntu|https://mirrors.kernel.org/ubuntu|g' \
            -e 's|https://security.ubuntu.com/ubuntu|https://mirrors.kernel.org/ubuntu|g' "$source"; \
        fi; \
      done; \
      refresh && download || exit 1; \
    fi; \
    apt-get install -y --no-download --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=import-build /app/import/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "LefteriaFc.RosterImport.dll"]

# Keep the API as the final/default target for existing Compose builds.
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
# DejaVu Sans regular/bold covers all Greek invoice glyphs; the original
# ReportLab design uses Noto/DejaVu and strips combining Greek marks.
# Use only Ubuntu-signed metadata and packages. If Canonical's archive
# is unreachable, use the fixed Linux Kernel Archives Ubuntu mirror.
# Keep HTTPS, the base image's keyrings and normal freshness verification.
RUN set -eu; \
    for source in /etc/apt/sources.list /etc/apt/sources.list.d/*.list /etc/apt/sources.list.d/*.sources; do \
      if [ -f "$source" ]; then \
        sed -i -e 's|http://archive.ubuntu.com/ubuntu|https://archive.ubuntu.com/ubuntu|g' \
          -e 's|http://security.ubuntu.com/ubuntu|https://security.ubuntu.com/ubuntu|g' "$source"; \
      fi; \
    done; \
    refresh() { apt-get -o Acquire::Retries=1 -o Acquire::http::Timeout=15 -o Acquire::https::Timeout=15 -o APT::Update::Error-Mode=any update; }; \
    download() { apt-get -o Acquire::Retries=1 -o Acquire::https::Timeout=15 install -y --download-only --no-install-recommends fonts-dejavu-core libgssapi-krb5-2; }; \
    if ! refresh || ! download; then \
      echo 'Primary Ubuntu package source unavailable; trying signed archive mirror'; \
      rm -rf /var/lib/apt/lists/*; \
      for source in /etc/apt/sources.list /etc/apt/sources.list.d/*.list /etc/apt/sources.list.d/*.sources; do \
        if [ -f "$source" ]; then \
          sed -i -e 's|https://archive.ubuntu.com/ubuntu|https://mirrors.kernel.org/ubuntu|g' \
            -e 's|https://security.ubuntu.com/ubuntu|https://mirrors.kernel.org/ubuntu|g' "$source"; \
        fi; \
      done; \
      refresh && download || exit 1; \
    fi; \
    apt-get install -y --no-download --no-install-recommends fonts-dejavu-core libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
# Exercise the framework-dependent publish on the final runtime as the app user.
RUN --network=none dotnet LefteriaFc.Api.dll --check-avatar-codec
ENTRYPOINT ["dotnet", "LefteriaFc.Api.dll"]
