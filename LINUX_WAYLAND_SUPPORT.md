# Linux Wayland Support for Todoly

This document describes the Linux Wayland support that has been added to the Todoly Avalonia application.

## Configuration

### X11Platform Options
The application now includes explicit Linux platform configuration in `Program.cs`:

```csharp
.With(new X11PlatformOptions
{
	UseEGL = true,
	UseDBusMenu = true,
})
```

**Key Settings:**
- **UseEGL**: Enables OpenGL rendering via EGL (Essential Graphics Library), which provides better compatibility with Wayland compositors
- **UseDBusMenu**: Enables D-Bus menu integration for native Linux desktop menu support

### Runtime Identifiers
The `Todoly.Desktop.csproj` now includes Linux runtime identifiers:
- `linux-x64` - 64-bit x86 Linux
- `linux-arm64` - 64-bit ARM Linux (e.g., Raspberry Pi 4+)
- `win-x64` - Windows 64-bit (existing)

## Building for Linux

### Prerequisites
- .NET 11.0 or later
- On Ubuntu/Debian:
  ```bash
  sudo apt-get install libgl1-mesa-glx libxkbcommon0 libxkbcommon-x11-0 libdbus-1-3
  ```

### Build Procedure

#### Self-contained executable (recommended for distribution)
```bash
dotnet publish -c Release -r linux-x64 --self-contained
# or for ARM64
dotnet publish -c Release -r linux-arm64 --self-contained
```

The published executable will be located at:
```
Todoly.Desktop/bin/Release/net11.0/linux-x64/publish/Todoly.Desktop
```

#### Framework-dependent executable
```bash
dotnet publish -c Release -r linux-x64
```

## Running on Linux

### Wayland Session
```bash
export DOTNET_EnableWriteXorExecute=0  # Required for Wayland on some systems
./Todoly.Desktop
```

### X11 Session
The application automatically detects and uses X11 when available:
```bash
./Todoly.Desktop
```

### Environment Variables
- `DOTNET_EnableWriteXorExecute=0` - Required on some Wayland systems to disable W^X enforcement
- `SDL_VIDEODRIVER=wayland` - Force Wayland backend (optional, normally auto-detected)

## Wayland Compatibility

### Supported Features
✅ Hardware acceleration via EGL  
✅ Native window decorations  
✅ D-Bus menu integration  
✅ Keyboard input  
✅ Mouse/pointer input  
✅ Touch input (where supported)  
✅ Clipboard support  

### Known Considerations
- Some older Wayland compositors may require `UseEGL = true` for optimal performance
- For best compatibility, test on both GNOME and KDE Plasma Wayland sessions
- Hardware acceleration requires proper GPU driver support

## Testing on Different Linux Distributions

### Ubuntu 24.04+ (GNOME Wayland)
```bash
# Install dependencies
sudo apt-get install libgl1-mesa-glx libxkbcommon0 libxkbcommon-x11-0 libdbus-1-3

# Build and run
dotnet publish -c Release -r linux-x64 --self-contained
export DOTNET_EnableWriteXorExecute=0
./Todoly.Desktop/bin/Release/net11.0/linux-x64/publish/Todoly.Desktop
```

### Fedora (GNOME/KDE Wayland)
```bash
# Install dependencies
sudo dnf install mesa-libGL libxkbcommon libxkbcommon-x11 dbus-libs

# Build and run
dotnet publish -c Release -r linux-x64 --self-contained
./Todoly.Desktop/bin/Release/net11.0/linux-x64/publish/Todoly.Desktop
```

### Arch Linux
```bash
# Install dependencies
sudo pacman -S mesa libxkbcommon libxkbcommon-x11 dbus

# Build and run
dotnet publish -c Release -r linux-x64 --self-contained
./Todoly.Desktop/bin/Release/net11.0/linux-x64/publish/Todoly.Desktop
```

## Desktop Integration

### Creating a .desktop Entry
Create `~/.local/share/applications/todoly.desktop`:

```ini
[Desktop Entry]
Type=Application
Name=Todoly
Comment=A todo list application
Exec=/path/to/Todoly.Desktop
Icon=todoly
Categories=Utility;
Terminal=false
```

### Installation as User Application
```bash
# From the project root
mkdir -p ~/.local/bin
cp Todoly.Desktop/bin/Release/net11.0/linux-x64/publish/Todoly.Desktop ~/.local/bin/

# Add to PATH if not already included
export PATH="$HOME/.local/bin:$PATH"
```

## Troubleshooting

### "Could not load native library" errors
**Solution:** Install missing dependencies (see Prerequisites)

### Application doesn't appear on Wayland
**Solution:** Ensure `DOTNET_EnableWriteXorExecute=0` is set, or try building with `UseEGL=true`

### Poor performance or graphical glitches
**Solution:** 
- Verify GPU drivers are up to date
- Try setting `SDL_VIDEODRIVER=wayland`
- Check for available Vulkan support with `vulkaninfo`

### Menu bar not appearing
**Solution:** The D-Bus menu integration should handle this automatically, but if not:
- Verify D-Bus is running: `echo $DBUS_SESSION_BUS_ADDRESS`
- Check dbus-daemon is accessible

## Additional Resources

- [Avalonia Linux Platform Documentation](https://docs.avaloniaui.net/docs/guides/platforms/linux)
- [Wayland Documentation](https://wayland.freedesktop.org/)
- [X11Platform Options Reference](https://docs.avaloniaui.net/api/Avalonia.X11/X11PlatformOptions)
