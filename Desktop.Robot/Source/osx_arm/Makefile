# Pin the minimum macOS version: by default clang targets the build host's version, so
# a binary built on a new macOS (CI runners included) would refuse to load on older ones.
CC=gcc -shared -mmacosx-version-min=11.0
FRAMEWORKS:= -framework Foundation -framework Cocoa
SOURCE=main.mm
OUT=-o ../../osx_arm.os
all:
	$(CC) $(SOURCE) $(FRAMEWORKS) $(OUT)