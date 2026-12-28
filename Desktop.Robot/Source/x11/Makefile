CC=gcc -shared
FRAMEWORKS:= -L/usr/X11/lib
OPTIONS:= -lX11 -lstdc++ -fPIC -lXtst
SOURCE=main.cpp
# One binary per CPU architecture; Desktop.Robot.Linux.Native picks the right one at runtime.
ifeq ($(shell uname -m),aarch64)
OUT=-o ../../x11_arm64.os
else
OUT=-o ../../x11.os
endif
all:
	$(CC) $(SOURCE) $(OUT) $(FRAMEWORKS) $(OPTIONS)
