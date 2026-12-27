# Running Todoly on Linux with Wayland

This guide provides step-by-step instructions for building and running the Todoly application on Linux with Wayland support.

## Quick Start

### From Linux
```bash
cd Todoly.Desktop
./../../build-linux.sh
```

### From Windows
```cmd
build-linux.bat
```

## Detailed Setup Instructions

### 1. Install Prerequisites

**Ubuntu/Debian:**
```bash
sudo apt-get update
sudo apt-get install -y \
  libgl1-mesa-glx \
  libxkbcommon0 \
  libxkbcommon-x11-0 \
  libdbus-1-3 \
  dotnet-sdk-11 \
  dotnet-runtime-11
```

**Fedora:**
```bash
sudo dnf install -y \
  mesa-libGL \
  libxkbcommon \
  libxkbcommon-x11 \
  dbus-libs \
  dotnet-sdk-11.0 \
  dotnet-runtime-11.0
```

**Arch Linux:**
```bash
sudo pacman -Sy
sudo pacman -S \
  mesa \
  libxkbcommon \
  libxkbcommon-x11 \
  dbus \
  dotnet-sdk \
  dotnet-runtime
```

**Alpine Linux:**
```bash
apk add --no-cache \
  mesa-gl \
  libxkbcommon \
  dbus \
  dotnet11-runtime \
  dotnet11-sdk
```

### 2. Build the Application

Navigate to the project directory:
```bash
cd /path/to/Todoly
```

Build for your architecture:

**64-bit x86:**
```bash
dotnet publish -c Release -r linux-x64 --self-contained
```

**ARM64 (Raspberry Pi, etc.):**
```bash
dotnet publish -c Release -r linux-arm64 --self-contained
```

**Framework-dependent (smaller, requires .NET runtime):**
```bash
dotnet publish -c Release -r linux-x64
```

### 3. Run the Application

Navigate to the published directory:

```bash
cd Todoly.Desktop/bin/Release/net11.0/linux-x64/publish
```

Set environment variables for Wayland compatibility:
```bash
export DOTNET_EnableWriteXorExecute=0
```

Run the application:
```bash
./Todoly.Desktop
```

## Desktop Integration

### Create a Desktop Entry

Create `~/.local/share/applications/todoly.desktop`:

```ini
[Desktop Entry]
Version=1.0
Type=Application
Name=Todoly
Comment=A todo list application built with Avalonia
Exec=/home/username/.local/bin/Todoly.Desktop
Icon=todoly
Categories=Utility;Productivity;
Terminal=false
StartupNotify=true
```

Replace `/home/username/.local/bin/Todoly.Desktop` with the actual path to your executable.

### Install Globally

```bash
# Create installation directory
sudo mkdir -p /opt/todoly

# Copy the application
sudo cp -r Todoly.Desktop/bin/Release/net11.0/linux-x64/publish/* /opt/todoly/

# Create symlink in /usr/local/bin
sudo ln -sf /opt/todoly/Todoly.Desktop /usr/local/bin/todoly

# Create desktop entry for all users
sudo tee /usr/share/applications/todoly.desktop > /dev/null << EOF
[Desktop Entry]
Version=1.0
Type=Application
Name=Todoly
Comment=A todo list application built with Avalonia
Exec=/opt/todoly/Todoly.Desktop
Categories=Utility;Productivity;
Terminal=false
StartupNotify=true
EOF

# Update desktop database
sudo update-desktop-database /usr/share/applications
```

Now you can launch Todoly from your application menu!

## Environment Variables

| Variable | Value | Purpose |
|----------|-------|---------|
| `DOTNET_EnableWriteXorExecute` | `0` | Disables W^X enforcement on Wayland (may be required) |
| `SDL_VIDEODRIVER` | `wayland` | Force Wayland backend (auto-detected normally) |
| `SDL_VIDEODRIVER` | `x11` | Force X11 backend |
| `QT_QPA_PLATFORM` | `wayland` | Force Wayland for Qt applications |
| `LIBGL_ALWAYS_INDIRECT` | `1` | Force indirect rendering (debugging) |

## Troubleshooting

### "Could not load native library" Error

**Cause:** Missing system libraries

**Solution:**
```bash
# Check which libraries are missing
ldd Todoly.Desktop

# Install missing packages (see Prerequisites section)
```

### Application crashes immediately on Wayland

**Cause:** W^X enforcement issue

**Solution:**
```bash
export DOTNET_EnableWriteXorExecute=0
./Todoly.Desktop
```

### Poor rendering or graphical glitches

**Causes:**
- GPU driver issues
- EGL not properly configured
- Missing graphics libraries

**Solutions:**
```bash
# Check OpenGL support
glxinfo | grep "OpenGL"

# Update drivers
sudo apt-get install --only-upgrade xserver-xorg-video-*

# Try X11 instead
SDL_VIDEODRIVER=x11 ./Todoly.Desktop
```

### Application window not appearing

**Cause:** D-Bus issues or display server not properly detected

**Solutions:**
```bash
# Verify D-Bus is running
echo $DBUS_SESSION_BUS_ADDRESS

# Start D-Bus if needed
eval $(dbus-launch --sh-syntax)

# Try running again
./Todoly.Desktop
```

### "No audio" or "Audio device not found"

This is typically not a Todoly issue. If your application uses audio:
```bash
# Check audio setup
aplay -l

# Install PulseAudio or PipeWire if needed
sudo apt-get install pulseaudio  # Ubuntu/Debian
sudo dnf install pulseaudio      # Fedora
```

## Performance Tips

### For Better Performance

1. **Use self-contained builds** - Better hardware compatibility
2. **Keep drivers updated** - Especially GPU drivers
3. **Use Release builds** - Faster than Debug builds
4. **Enable hardware acceleration** - Verify with `glxinfo | grep direct`

### For Minimal Size

Build framework-dependent (requires .NET runtime):
```bash
dotnet publish -c Release -r linux-x64
```

Typical sizes:
- Self-contained: ~100-150 MB
- Framework-dependent: ~15-25 MB

## Cross-Platform Development

### From Windows to Linux

1. Install .NET 11 SDK on Windows
2. Run `build-linux.bat`
3. Transfer the generated executable to Linux
4. Run as described in "Run the Application" section

### From macOS to Linux

Install cross-compilation tools:
```bash
brew install dotnet
cd /path/to/Todoly
dotnet publish -c Release -r linux-x64 --self-contained
# Transfer executable to Linux target
```

## Testing on Different Wayland Compositors

### GNOME (Wayland session)
```bash
# Log in to GNOME with Wayland
./Todoly.Desktop
```

### KDE Plasma (Wayland session)
```bash
# Log in to Plasma with Wayland
./Todoly.Desktop
```

### Weston (reference implementation)
```bash
# Start Weston
weston

# In Weston, run
./Todoly.Desktop
```

### Sway (tiling Wayland)
```bash
# In Sway WM
./Todoly.Desktop
```

## Additional Resources

- [Avalonia Linux Platform Guide](https://docs.avaloniaui.net/docs/guides/platforms/linux)
- [Wayland Documentation](https://wayland.freedesktop.org/)
- [.NET Cross-Platform Publishing](https://docs.microsoft.com/en-us/dotnet/core/rid-catalog)
- [Desktop Entry Specification](https://specifications.freedesktop.org/desktop-entry-spec/)

## Support

If you encounter issues:

1. Check the troubleshooting section above
2. Verify all prerequisites are installed
3. Try running with debug output: `AVALONIA_DEBUG=1 ./Todoly.Desktop`
4. Check system logs: `journalctl -xe`
5. Report issues with your distribution and Wayland compositor details
