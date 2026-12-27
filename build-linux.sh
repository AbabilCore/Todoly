#!/usr/bin/env bash
# Build script for Todoly on Linux with Wayland support

set -e

SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
PROJECT_DIR="$SCRIPT_DIR/Todoly.Desktop"

# Color output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
NC='\033[0m' # No Color

echo -e "${YELLOW}Building Todoly for Linux with Wayland support...${NC}"

# Determine architecture
ARCH=$(uname -m)
if [ "$ARCH" = "x86_64" ]; then
	RID="linux-x64"
elif [ "$ARCH" = "aarch64" ]; then
	RID="linux-arm64"
else
	echo -e "${RED}Unsupported architecture: $ARCH${NC}"
	exit 1
fi

echo -e "${GREEN}Building for $ARCH ($RID)${NC}"

# Build type (default: Release)
BUILD_TYPE=${1:-Release}
echo -e "${GREEN}Build type: $BUILD_TYPE${NC}"

# Option for self-contained build
SELF_CONTAINED=${2:---self-contained}

# Run the build
cd "$PROJECT_DIR"
echo ""
echo -e "${YELLOW}Running: dotnet publish -c $BUILD_TYPE -r $RID $SELF_CONTAINED${NC}"
echo ""

dotnet publish -c "$BUILD_TYPE" -r "$RID" "$SELF_CONTAINED"

OUTPUT_PATH="$PROJECT_DIR/bin/$BUILD_TYPE/net11.0/$RID/publish/Todoly.Desktop"

if [ -f "$OUTPUT_PATH" ]; then
	echo ""
	echo -e "${GREEN}✓ Build successful!${NC}"
	echo -e "${GREEN}Executable location: $OUTPUT_PATH${NC}"
	echo ""
	echo "To run the application:"
	echo "  export DOTNET_EnableWriteXorExecute=0"
	echo "  $OUTPUT_PATH"
else
	echo -e "${RED}✗ Build failed: executable not found${NC}"
	exit 1
fi
