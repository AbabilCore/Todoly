#!/usr/bin/env bash
# Build Linux packages from the Todoly.Desktop publish output:
# .deb, .rpm, .apk, Arch Linux .pkg.tar.zst, .ipk, Flatpak .flatpak, Snap .snap, and AppImage.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
NFPM_VERSION="2.49.2"
DIST_DIR="${DIST_DIR:-$ROOT/artifacts/packages}"
CONFIG="$ROOT/packaging/linux/nfpm.yaml"
FLATPAK_ID="org.todoly.Todoly"
FLATPAK_RUNTIME="${FLATPAK_RUNTIME:-26.08}"

case "$(uname -m)" in
  x86_64)
    RID_ARCH="x64"; NFPM_ARCH="amd64"; NFPM_ASSET_ARCH="x86_64"
    FLATPAK_ARCH="x86_64"; SNAP_ARCH="amd64"; APPIMAGE_ARCH="x86_64" ;;
  aarch64|arm64)
    RID_ARCH="arm64"; NFPM_ARCH="arm64"; NFPM_ASSET_ARCH="arm64"
    FLATPAK_ARCH="aarch64"; SNAP_ARCH="arm64"; APPIMAGE_ARCH="arm64" ;;
  *) echo "Unsupported machine: $(uname -m)" >&2; exit 1 ;;
esac

RID="${RID:-linux-$RID_ARCH}"
PUBLISH_DIR="${PUBLISH_DIR:-$ROOT/Todoly.Desktop/bin/Release/net11.0/$RID/publish}"

if [ "${1:-}" != "--no-publish" ]; then
  dotnet publish "$ROOT/Todoly.Desktop/Todoly.Desktop.csproj" -r "$RID" -c Release
fi

if [ ! -f "$PUBLISH_DIR/Todoly.Desktop" ]; then
  echo "Publish output not found: $PUBLISH_DIR" >&2
  echo "Run: dotnet publish Todoly.Desktop/Todoly.Desktop.csproj -r $RID" >&2
  exit 1
fi

if [ -z "${VERSION:-}" ]; then
  if exact="$(git -C "$ROOT" describe --tags --exact-match 2>/dev/null)"; then
    VERSION="${exact#v}"
  else
    VERSION="0.1.0"
    if hash="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null)"; then
      VERSION="0.1.0+git.$hash"
    fi
  fi
fi
# RPM versions cannot contain a hyphen.
VERSION="${VERSION//-/\~}"

escape_sed() {
  printf '%s' "$1" | sed -e 's/[&|\\]/\\&/g'
}

TEMP_PATHS=()
cleanup() {
  if [ "${#TEMP_PATHS[@]}" -gt 0 ]; then
    rm -rf "${TEMP_PATHS[@]}"
  fi
}
trap cleanup EXIT

find_nfpm() {
  if [ -n "${NFPM:-}" ] && [ -x "$NFPM" ]; then
    echo "$NFPM"
    return
  fi
  if command -v nfpm >/dev/null 2>&1; then
    command -v nfpm
    return
  fi

  local cache_dir="${XDG_CACHE_HOME:-$HOME/.cache}/todoly-packaging"
  local binary="$cache_dir/nfpm-$NFPM_VERSION"
  if [ ! -x "$binary" ]; then
    mkdir -p "$cache_dir"
    local url="https://github.com/goreleaser/nfpm/releases/download/v$NFPM_VERSION/nfpm_${NFPM_VERSION}_Linux_${NFPM_ASSET_ARCH}.tar.gz"
    local tmp
    tmp="$(mktemp -d)"
    curl -fsSL "$url" -o "$tmp/nfpm.tar.gz"
    tar -xzf "$tmp/nfpm.tar.gz" -C "$tmp" nfpm
    install -m 0755 "$tmp/nfpm" "$binary"
    rm -rf "$tmp"
  fi
  echo "$binary"
}

build_nfpm_packages() {
  local nfpm_bin
  nfpm_bin="$(find_nfpm)"

  # nfpm does not expand environment variables in the config, so fill the template here.
  local generated
  generated="$(mktemp)"
  TEMP_PATHS+=("$generated")
  sed -e "s|\${ROOT}|$(escape_sed "$ROOT")|g" \
      -e "s|\${PUBLISH_DIR}|$(escape_sed "$PUBLISH_DIR")|g" \
      -e "s|\${VERSION}|$(escape_sed "$VERSION")|g" \
      -e "s|\${ARCH}|$(escape_sed "$NFPM_ARCH")|g" \
      "$CONFIG" > "$generated"

  local packager
  for packager in deb rpm archlinux ipk; do
    "$nfpm_bin" package --config "$generated" --packager "$packager" --target "$DIST_DIR/"
  done

  # Alpine versions cannot contain '+' or '~'.
  local apk_version="${VERSION//+/_}"
  apk_version="${apk_version//\~/_}"
  local apk_config
  apk_config="$(mktemp)"
  TEMP_PATHS+=("$apk_config")
  sed -e "s|^version: .*|version: $(escape_sed "$apk_version")|" \
      "$generated" > "$apk_config"
  "$nfpm_bin" package --config "$apk_config" --packager apk --target "$DIST_DIR/"
}

SC_PUBLISH_DIR=""
ensure_self_contained_publish() {
  if [ -n "$SC_PUBLISH_DIR" ]; then
    return
  fi
  # Flatpak and AppImage must run without a host .NET runtime.
  SC_PUBLISH_DIR="$(mktemp -d)"
  TEMP_PATHS+=("$SC_PUBLISH_DIR")
  dotnet publish "$ROOT/Todoly.Desktop/Todoly.Desktop.csproj" -r "$RID" -c Release \
    --self-contained true -o "$SC_PUBLISH_DIR" --nologo -v q
}

build_flatpak() {
  if ! command -v flatpak >/dev/null 2>&1; then
    echo "Skipping Flatpak bundle: flatpak is not installed." >&2
    return
  fi

  ensure_self_contained_publish

  local work
  work="$(mktemp -d)"
  TEMP_PATHS+=("$work")

  local build="$work/build"
  mkdir -p "$build/files/opt" "$build/files/bin"
  cp -a "$SC_PUBLISH_DIR" "$build/files/opt/todoly"

  cat > "$build/files/bin/todoly" <<'EOF'
#!/bin/sh
exec /app/opt/todoly/Todoly.Desktop "$@"
EOF
  chmod 0755 "$build/files/bin/todoly"

  cat > "$build/metadata" <<EOF
[Application]
name=$FLATPAK_ID
runtime=org.freedesktop.Platform/$FLATPAK_ARCH/$FLATPAK_RUNTIME
sdk=org.freedesktop.Sdk/$FLATPAK_ARCH/$FLATPAK_RUNTIME
EOF

  # Avalonia uses X11 (through XWayland on Wayland). Do not use fallback-x11:
  # it hides DISPLAY when Wayland is present, and the app then fails to start.
  (cd "$build" && flatpak build-finish --command=todoly \
    --share=network --share=ipc \
    --socket=x11 --socket=wayland \
    --device=dri . >/dev/null)

  local export="$build/export/share"
  mkdir -p "$export/applications" "$export/metainfo" \
    "$export/icons/hicolor/scalable/apps" "$export/icons/hicolor/256x256/apps"
  cp "$ROOT/packaging/flatpak/$FLATPAK_ID.desktop" "$export/applications/"
  cp "$ROOT/packaging/flatpak/$FLATPAK_ID.metainfo.xml" "$export/metainfo/"
  cp "$ROOT/Todoly/Assets/todoly-icon.svg" "$export/icons/hicolor/scalable/apps/$FLATPAK_ID.svg"
  cp "$ROOT/Todoly/Assets/Icon.png" "$export/icons/hicolor/256x256/apps/$FLATPAK_ID.png"

  local repo="$work/repo"
  local bundle="$DIST_DIR/todoly-${VERSION}-${FLATPAK_ARCH}.flatpak"
  flatpak build-export --arch="$FLATPAK_ARCH" --subject="Todoly $VERSION" "$repo" "$build" stable
  flatpak build-bundle --arch="$FLATPAK_ARCH" "$repo" "$bundle" "$FLATPAK_ID" stable
  echo "created package: $bundle"
}

build_snap() {
  if ! command -v mksquashfs >/dev/null 2>&1; then
    echo "Skipping Snap package: mksquashfs is not installed (install squashfs-tools)." >&2
    return
  fi

  local work
  work="$(mktemp -d)"
  TEMP_PATHS+=("$work")
  local stage="$work/stage"
  mkdir -p "$stage/meta/gui" "$stage/bin" "$stage/opt"
  cp -a "$PUBLISH_DIR" "$stage/opt/todoly"
  cp "$ROOT/packaging/snap/bin/todoly" "$stage/bin/todoly"
  chmod 0755 "$stage/bin/todoly"
  cp "$ROOT/packaging/snap/todoly.desktop" "$stage/meta/gui/todoly.desktop"
  cp "$ROOT/Todoly/Assets/Icon.png" "$stage/meta/gui/todoly.png"

  sed -e "s|\${VERSION}|$(escape_sed "$VERSION")|g" \
      -e "s|\${SNAP_ARCH}|$(escape_sed "$SNAP_ARCH")|g" \
      "$ROOT/packaging/snap/snap.yaml" > "$stage/meta/snap.yaml"

  local snap="$DIST_DIR/todoly_${VERSION}_${SNAP_ARCH}.snap"
  mksquashfs "$stage" "$snap" -noappend -comp xz -all-root -no-xattrs >/dev/null
  echo "created package: $snap"
}

build_appimage() {
  local tool=""
  if [ -n "${APPIMAGETOOL:-}" ] && [ -x "$APPIMAGETOOL" ]; then
    tool="$APPIMAGETOOL"
  elif command -v appimagetool >/dev/null 2>&1; then
    tool="$(command -v appimagetool)"
  else
    local cache_dir="${XDG_CACHE_HOME:-$HOME/.cache}/todoly-packaging"
    tool="$cache_dir/appimagetool-$APPIMAGE_ARCH.AppImage"
    if [ ! -x "$tool" ]; then
      mkdir -p "$cache_dir"
      curl -fsSL "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$APPIMAGE_ARCH.AppImage" -o "$tool"
      chmod 0755 "$tool"
    fi
  fi

  ensure_self_contained_publish

  local work
  work="$(mktemp -d)"
  TEMP_PATHS+=("$work")
  local appdir="$work/Todoly.AppDir"
  mkdir -p "$appdir/opt"
  cp -a "$SC_PUBLISH_DIR" "$appdir/opt/todoly"
  cp "$ROOT/packaging/linux/todoly.desktop" "$appdir/todoly.desktop"
  cp "$ROOT/Todoly/Assets/Icon.png" "$appdir/todoly.png"
  cp "$ROOT/Todoly/Assets/Icon.png" "$appdir/.DirIcon"

  cat > "$appdir/AppRun" <<'EOF'
#!/bin/sh
HERE="${APPDIR:-$(dirname "$(readlink -f "$0")")}"
exec "$HERE/opt/todoly/Todoly.Desktop" "$@"
EOF
  chmod 0755 "$appdir/AppRun"

  local appimage="$DIST_DIR/todoly-${VERSION}-${APPIMAGE_ARCH}.AppImage"
  # FUSE may be unavailable in some build environments; extract and run in that case.
  if ! ARCH="$APPIMAGE_ARCH" "$tool" "$appdir" "$appimage" >/dev/null 2>&1; then
    ARCH="$APPIMAGE_ARCH" APPIMAGE_EXTRACT_AND_RUN=1 "$tool" "$appdir" "$appimage"
  fi
  chmod 0755 "$appimage"
  echo "created package: $appimage"
}

mkdir -p "$DIST_DIR"
build_nfpm_packages
build_flatpak
build_snap
build_appimage

echo "Packages written to $DIST_DIR:"
ls -1 "$DIST_DIR"
