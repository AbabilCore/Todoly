#!/usr/bin/env bash
set -euo pipefail

usage() {
    printf 'Usage: %s <deb|rpm|arch|apk|flatpak|snap> <linux-x64|linux-arm64|linux-musl-x64|linux-musl-arm64> [version]\n' "$0" >&2
    exit 2
}

[[ $# -ge 2 && $# -le 3 ]] || usage

format=$1
rid=$2
version=${3:-1.0.0}
[[ "$version" =~ ^[0-9]+(\.[0-9]+){1,3}$ ]] || {
    printf 'Invalid version: %s\n' "$version" >&2
    exit 2
}

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repo_root=$(cd -- "$script_dir/../.." && pwd)
output_dir="$repo_root/artifacts/linux-packages"
source_dir="$repo_root/packaging/linux"
project="$repo_root/Todoly.Desktop/Todoly.Desktop.csproj"
arch=$(uname -m)

require_tool() {
    if ! command -v "$1" >/dev/null 2>&1; then
        printf 'Required native packaging command not found: %s\n' "$1" >&2
        exit 1
    fi
}

native_rid() {
    case "$arch" in
        x86_64) printf 'linux-x64\n' ;;
        aarch64|arm64) printf 'linux-arm64\n' ;;
        *)
            printf 'Unsupported native architecture: %s\n' "$arch" >&2
            exit 1
            ;;
    esac
}

check_native_arch() {
    local requested
    requested=$(native_rid)
    if [[ "$1" != "$requested" ]]; then
        printf '%s packages must be built natively: requested %s on %s\n' "$2" "$1" "$requested" >&2
        exit 1
    fi
}

publish_app() {
    local target_rid=$1
    local destination="$repo_root/artifacts/$target_rid"
    rm -rf "$destination"
    mkdir -p "$destination"
    dotnet publish "$project" --configuration Release --runtime "$target_rid" --self-contained false --output "$destination" >&2
    if [[ ! -x "$destination/Todoly.Desktop" ]]; then
        printf 'Publish did not produce an executable at %s/Todoly.Desktop\n' "$destination" >&2
        exit 1
    fi
    if [[ -e "$destination/libcoreclr.so" ]]; then
        printf 'Publish unexpectedly included the self-contained .NET runtime at %s\n' "$destination" >&2
        exit 1
    fi
    printf '%s\n' "$destination"
}

stage_dotnet_runtime() {
    local destination=$1
    local target_rid=$2
    local runtime_arch
    case "$target_rid" in
        linux-x64) runtime_arch=x64 ;;
        linux-arm64) runtime_arch=arm64 ;;
        *) printf 'Sandbox runtime staging does not support RID %s\n' "$target_rid" >&2; exit 2 ;;
    esac

    require_tool curl
    local installer
    installer=$(mktemp "${TMPDIR:-/tmp}/todoly-dotnet-install.XXXXXX")
    if ! curl -fSL --retry 3 https://dot.net/v1/dotnet-install.sh -o "$installer"; then
        rm -f "$installer"
        printf 'Failed to download the official .NET installer script.\n' >&2
        exit 1
    fi
    if ! bash "$installer" --runtime aspnetcore --channel 11.0 --architecture "$runtime_arch" \
        --install-dir "$destination" --no-path; then
        rm -f "$installer"
        printf 'Failed to stage the official .NET 11 ASP.NET Core runtime for %s.\n' "$target_rid" >&2
        exit 1
    fi
    rm -f "$installer"
}

stage_app_payload() {
    local destination=$1
    local publish_dir=$2
    local target_rid=$3
    mkdir -p "$destination"
    cp -a "$publish_dir/." "$destination/"
    rm -f "$destination/todoly-mcp/Todoly.McpServer.exe"
    if [[ -d "$destination/todoly-mcp/runtimes" ]]; then
        local runtime_dir
        for runtime_dir in "$destination/todoly-mcp/runtimes"/*; do
            [[ -d "$runtime_dir" ]] || continue
            [[ "${runtime_dir##*/}" == "$target_rid" ]] || rm -rf "$runtime_dir"
        done
    fi
    find "$destination" -type d -exec chmod 0755 {} +
    find "$destination" -type f -exec chmod 0644 {} +
    for executable in "$destination/Todoly.Desktop" "$destination/todoly-mcp/Todoly.McpServer"; do
        [[ ! -f "$executable" ]] || chmod 0755 "$executable"
    done
    find "$destination" -type f -name '*.so' -exec chmod 0755 {} +
}

stage_common() {
    local destination=$1
    local publish_dir=$2
    local target_rid=$3
    stage_app_payload "$destination" "$publish_dir" "$target_rid"
    install -Dm644 "$repo_root/Todoly/Assets/Icon.png" "$destination/todoly.png"
    install -Dm644 "$repo_root/Todoly/Assets/todoly-icon.svg" "$destination/todoly-icon.svg"
    install -Dm644 "$repo_root/LICENSE.txt" "$destination/LICENSE.txt"
}

write_desktop_file() {
    local destination=$1
    local exec_command=$2
    local icon=${3:-todoly}
    cat > "$destination" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=Todoly
Comment=Offline-first to-do app
Exec=$exec_command
Icon=$icon
Terminal=false
Categories=Utility;
StartupWMClass=todoly
StartupNotify=true
EOF
}

copy_packages() {
    local search_dir=$1
    local pattern=$2
    local max_depth=${3:-}
    local -a packages
    if [[ -n "$max_depth" ]]; then
        mapfile -d '' packages < <(find "$search_dir" -maxdepth "$max_depth" -type f -name "$pattern" -print0)
    else
        mapfile -d '' packages < <(find "$search_dir" -type f -name "$pattern" -print0)
    fi
    if [[ ${#packages[@]} -eq 0 ]]; then
        printf 'Native package builder produced no %s package in %s\n' "$pattern" "$search_dir" >&2
        exit 1
    fi
    cp -- "${packages[@]}" "$output_dir/"
}

package_deb() {
    local target_rid=$1
    local publish_dir=$2
    require_tool dpkg-deb
    local deb_arch
    case "$target_rid" in
        linux-x64) deb_arch=amd64 ;;
        linux-arm64) deb_arch=arm64 ;;
        *) printf 'DEB requires a glibc RID, not %s\n' "$target_rid" >&2; exit 2 ;;
    esac
    local work
    work=$(mktemp -d "${TMPDIR:-/tmp}/todoly-deb-${deb_arch}.XXXXXX")
    local root="$work/root"
    mkdir -p "$root/DEBIAN" "$root/usr/lib/todoly" "$root/usr/bin" "$root/usr/share/doc/todoly" \
        "$root/usr/share/applications" "$root/usr/share/icons/hicolor/256x256/apps" \
        "$root/usr/share/icons/hicolor/scalable/apps"
    stage_app_payload "$root/usr/lib/todoly" "$publish_dir" "$target_rid"
    ln -s ../lib/todoly/Todoly.Desktop "$root/usr/bin/todoly"
    write_desktop_file "$root/usr/share/applications/todoly.desktop" todoly
    install -m644 "$repo_root/Todoly/Assets/Icon.png" "$root/usr/share/icons/hicolor/256x256/apps/todoly.png"
    install -m644 "$repo_root/Todoly/Assets/todoly-icon.svg" "$root/usr/share/icons/hicolor/scalable/apps/todoly.svg"
    install -m644 "$repo_root/LICENSE.txt" "$root/usr/share/doc/todoly/copyright"
    cat > "$root/DEBIAN/control" <<EOF
Package: todoly
Version: $version
Section: utils
Priority: optional
Architecture: $deb_arch
Maintainer: Todoly contributors
Depends: dotnet-runtime-11.0, aspnetcore-runtime-11.0, libc6, libgcc-s1, libstdc++6, libfontconfig1, libfreetype6, libx11-6, libxext6, libxrender1, libice6, libsm6, libxcb1, libxkbcommon0, libwayland-client0
Description: Offline-first to-do app
 Todoly is a lightweight desktop task manager.
EOF
    dpkg-deb --build --root-owner-group "$root" "$output_dir/todoly_${version}_${deb_arch}.deb"
    rm -rf "$work"
}

package_rpm() {
    local target_rid=$1
    local publish_dir=$2
    require_tool rpmbuild
    local rpm_arch
    case "$target_rid" in
        linux-x64) rpm_arch=x86_64 ;;
        linux-arm64) rpm_arch=aarch64 ;;
        *) printf 'RPM requires a glibc RID, not %s\n' "$target_rid" >&2; exit 2 ;;
    esac
    check_native_arch "$target_rid" RPM
    local topdir
    topdir=$(mktemp -d "${TMPDIR:-/tmp}/todoly-rpm-${rpm_arch}.XXXXXX")
    mkdir -p "$topdir"/{BUILD,BUILDROOT,RPMS,SOURCES,SPECS,SRPMS}
    local payload="$topdir/SOURCES/todoly-$version"
    mkdir -p "$payload"
    stage_app_payload "$payload" "$publish_dir" "$target_rid"
    tar -C "$topdir/SOURCES" -czf "$topdir/SOURCES/todoly-publish.tar.gz" "todoly-$version"
    cp "$repo_root/Todoly/Assets/Icon.png" "$topdir/SOURCES/todoly.png"
    cp "$repo_root/Todoly/Assets/todoly-icon.svg" "$topdir/SOURCES/todoly-icon.svg"
    cp "$repo_root/LICENSE.txt" "$topdir/SOURCES/LICENSE.txt"
    write_desktop_file "$topdir/SOURCES/todoly.desktop" todoly
    sed "s/@VERSION@/$version/g" "$source_dir/rpm/todoly.spec.in" > "$topdir/SPECS/todoly.spec"
    rpmbuild -bb --define "_topdir $topdir" "$topdir/SPECS/todoly.spec"
    copy_packages "$topdir/RPMS" '*.rpm'
    rm -rf "$topdir"
}

package_arch() {
    local target_rid=$1
    local publish_dir=$2
    require_tool makepkg
    check_native_arch "$target_rid" Arch
    local work
    work=$(mktemp -d "${TMPDIR:-/tmp}/todoly-arch-XXXXXX")
    cp "$source_dir/arch/PKGBUILD.in" "$work/PKGBUILD"
    sed -i "s/@VERSION@/$version/g" "$work/PKGBUILD"
    stage_app_payload "$work/publish" "$publish_dir" "$target_rid"
    tar -C "$work/publish" -czf "$work/todoly-publish.tar.gz" .
    cp "$repo_root/Todoly/Assets/Icon.png" "$work/todoly.png"
    cp "$repo_root/Todoly/Assets/todoly-icon.svg" "$work/todoly-icon.svg"
    cp "$repo_root/LICENSE.txt" "$work/LICENSE.txt"
    write_desktop_file "$work/todoly.desktop" todoly
    (cd "$work" && makepkg --noconfirm --clean)
    copy_packages "$work" '*.pkg.tar.*' 1
    rm -rf "$work"
}

package_apk() {
    local target_rid=$1
    local publish_dir=$2
    require_tool abuild
    check_native_arch "${target_rid/linux-musl-/linux-}" Alpine
    if [[ "$target_rid" != linux-musl-* ]]; then
        printf 'APK requires a musl RID, not %s\n' "$target_rid" >&2
        exit 2
    fi
    local work
    work=$(mktemp -d "${TMPDIR:-/tmp}/todoly-apk-XXXXXX")
    cp "$source_dir/alpine/APKBUILD.in" "$work/APKBUILD"
    sed -i "s/@VERSION@/$version/g" "$work/APKBUILD"
    stage_app_payload "$work/publish" "$publish_dir" "$target_rid"
    tar -C "$work/publish" -czf "$work/todoly-publish.tar.gz" .
    cp "$repo_root/Todoly/Assets/Icon.png" "$work/todoly.png"
    cp "$repo_root/Todoly/Assets/todoly-icon.svg" "$work/todoly-icon.svg"
    cp "$repo_root/LICENSE.txt" "$work/LICENSE.txt"
    write_desktop_file "$work/todoly.desktop" todoly
    (cd "$work" && abuild checksum && REPODEST="$work/repository" abuild -r)
    copy_packages "$work/repository" "todoly-${version}-r*.apk"
    rm -rf "$work"
}

package_flatpak() {
    local target_rid=$1
    local publish_dir=$2
    require_tool flatpak-builder
    require_tool flatpak
    check_native_arch "$target_rid" Flatpak
    local work
    work=$(mktemp -d "${TMPDIR:-/tmp}/todoly-flatpak-XXXXXX")
    local staged="$work/source"
    mkdir -p "$staged"
    mkdir -p "$staged/bin"
    stage_common "$staged/app" "$publish_dir" "$target_rid"
    stage_dotnet_runtime "$staged/dotnet" "$target_rid"
    write_desktop_file "$staged/app/com.moheshwar.Todoly.desktop" todoly com.moheshwar.Todoly
    ln -s ../app/Todoly.Desktop "$staged/bin/todoly"
    ln -s ../dotnet/dotnet "$staged/bin/dotnet"
    local manifest="$work/com.moheshwar.Todoly.yml"
    sed "s|@SOURCE_DIR@|$staged|g" "$source_dir/flatpak/com.moheshwar.Todoly.yml.in" > "$manifest"
    flatpak-builder --user --force-clean --disable-rofiles-fuse --default-branch=stable \
        --install-deps-from=flathub --state-dir="$work/state" --repo="$work/repo" \
        "$work/build" "$manifest"
    flatpak build-bundle --runtime-repo=https://dl.flathub.org/repo/flathub.flatpakrepo \
        "$work/repo" "$output_dir/Todoly_${version}_$(native_rid).flatpak" com.moheshwar.Todoly stable
    rm -rf "$work"
}

package_snap() {
    local target_rid=$1
    local publish_dir=$2
    require_tool snapcraft
    check_native_arch "$target_rid" Snap
    local work
    work=$(mktemp -d "${TMPDIR:-/tmp}/todoly-snap-XXXXXX")
    local staged="$work/source"
    stage_common "$staged/app" "$publish_dir" "$target_rid"
    stage_dotnet_runtime "$staged/dotnet" "$target_rid"
    mkdir -p "$staged/bin"
    ln -s ../app/Todoly.Desktop "$staged/bin/todoly"
    ln -s ../dotnet/dotnet "$staged/bin/dotnet"
    write_desktop_file "$staged/app/todoly.desktop" bin/todoly
    local manifest="$work/snapcraft.yaml"
    sed -e "s/@VERSION@/$version/g" -e "s|@SOURCE_DIR@|$staged|g" \
        "$source_dir/snap/snapcraft.yaml.in" > "$manifest"
    (cd "$work" && snapcraft --destructive-mode)
    copy_packages "$work" 'todoly_*.snap' 1
    rm -rf "$work"
}

case "$format" in
    deb|rpm|arch|apk|flatpak|snap) ;;
    *) usage ;;
esac

case "$format" in
    deb)
        [[ "$rid" == linux-x64 || "$rid" == linux-arm64 ]] || usage
        require_tool dpkg-deb
        ;;
    rpm)
        [[ "$rid" == linux-x64 || "$rid" == linux-arm64 ]] || usage
        check_native_arch "$rid" RPM
        require_tool rpmbuild
        ;;
    arch)
        [[ "$rid" == linux-x64 || "$rid" == linux-arm64 ]] || usage
        check_native_arch "$rid" Arch
        require_tool makepkg
        ;;
    apk)
        [[ "$rid" == linux-musl-x64 || "$rid" == linux-musl-arm64 ]] || usage
        check_native_arch "${rid/linux-musl-/linux-}" Alpine
        require_tool abuild
        ;;
    flatpak)
        [[ "$rid" == linux-x64 || "$rid" == linux-arm64 ]] || usage
        check_native_arch "$rid" Flatpak
        require_tool flatpak-builder
        require_tool flatpak
        ;;
    snap)
        [[ "$rid" == linux-x64 || "$rid" == linux-arm64 ]] || usage
        check_native_arch "$rid" Snap
        require_tool snapcraft
        ;;
esac

mkdir -p "$output_dir"
publish_dir=$(publish_app "$rid")
case "$format" in
    deb) package_deb "$rid" "$publish_dir" ;;
    rpm) package_rpm "$rid" "$publish_dir" ;;
    arch) package_arch "$rid" "$publish_dir" ;;
    apk) package_apk "$rid" "$publish_dir" ;;
    flatpak) package_flatpak "$rid" "$publish_dir" ;;
    snap) package_snap "$rid" "$publish_dir" ;;
esac

printf 'Packages written to %s\n' "$output_dir"
