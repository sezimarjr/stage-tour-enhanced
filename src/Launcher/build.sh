#!/bin/sh
set -e
cd "$(dirname "$0")"
mkdir -p bin
API=/usr/lib/mono/4.8-api
mcs -nologo -target:winexe -platform:anycpu -optimize+ -nostdlib -noconfig -out:bin/StageTourEnhancedLauncher.exe \
  -lib:$API -lib:$API/Facades \
  -r:mscorlib.dll -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll \
  -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll \
  -resource:fonts/BebasNeue-Regular.ttf,BebasNeue-Regular.ttf -resource:fonts/Saira-Regular.ttf,Saira-Regular.ttf -resource:fonts/Saira-SemiBold.ttf,Saira-SemiBold.ttf \
  Core.cs UI.cs ../Charts/ConPackage.cs ../Charts/Dta.cs ../Charts/RbSong.cs ../Charts/XboxImage.cs
