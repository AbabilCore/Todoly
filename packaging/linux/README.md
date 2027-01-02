# Linux packages

The package entry point uses only the native package builders: `dpkg-deb`,
`rpmbuild`, `makepkg`, `abuild`, `flatpak-builder`/`flatpak`, and `snapcraft`.
It does not use a cross-format packaging wrapper. The application is published
before packaging with `dotnet publish --runtime <RID> --self-contained false`.
The DEB, RPM, Arch, and APK packages declare .NET 11 and ASP.NET Core 11 runtime
dependencies. Flatpak and Snap stage those framework runtimes inside their
sandboxes because they cannot use the host's runtime.

From the repository root, for example:

```sh
bash packaging/linux/package-linux.sh deb linux-x64 1.0.0
bash packaging/linux/package-linux.sh rpm linux-arm64 1.0.0
bash packaging/linux/package-linux.sh arch linux-x64 1.0.0
bash packaging/linux/package-linux.sh apk linux-musl-x64 1.0.0
bash packaging/linux/package-linux.sh flatpak linux-x64 1.0.0
bash packaging/linux/package-linux.sh snap linux-x64 1.0.0
```

The individual publish commands are also supported directly:

```sh
dotnet publish Todoly.Desktop/Todoly.Desktop.csproj -c Release -r linux-x64 --self-contained false
dotnet publish Todoly.Desktop/Todoly.Desktop.csproj -c Release -r linux-arm64 --self-contained false
dotnet publish Todoly.Desktop/Todoly.Desktop.csproj -c Release -r linux-musl-x64 --self-contained false
dotnet publish Todoly.Desktop/Todoly.Desktop.csproj -c Release -r linux-musl-arm64 --self-contained false
dotnet publish Todoly.Desktop/Todoly.Desktop.csproj -c Release -r win-x64 --self-contained false
```

DEB packages can be built for either supported glibc architecture. RPM, Arch,
Alpine, Flatpak, and Snap builds must run on the matching native architecture;
Arch and Alpine also require their native distribution. Run `makepkg` as an
unprivileged user, and configure Alpine's standard `abuild` signing key with
`abuild-keygen -a -i`. The corresponding native package command must be
installed. Flatpak builds need the Flathub remote configured for the
Freedesktop 25.08 runtime and SDK. Snapcraft uses its native destructive build
mode, which requires a supported Ubuntu build host.

Flatpak and Snap builds require `curl` and network access to download the
official .NET 11 ASP.NET Core runtime for the target architecture. The runtime
is downloaded from Microsoft's portable Linux distribution instead of copying
the build host's distro-specific binaries, which may require a newer glibc than
the sandbox provides. The Windows Inno Setup installer downloads and installs
the official ASP.NET Core 11 runtime when it is missing. APK uses musl RIDs
because Alpine does not provide glibc by default.

Packages are written to `artifacts/linux-packages/`; publish outputs are kept
under `artifacts/<RID>/`.
