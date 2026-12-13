#!/bin/sh
# Build di Linux: butuh .NET SDK (untuk csc.dll) + reference assemblies .NET Framework 4.8
# (git clone https://github.com/mono/reference-assemblies -> folder v4.8). Contoh: R=/tmp/refasm/v4.8 ./build.sh
R=${R:-/tmp/refasm/v4.8}
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1)
mkdir -p bin
dotnet "$CSC" -nologo -noconfig -nostdlib+ -target:winexe -platform:anycpu -optimize+ -langversion:latest -nullable:enable \
  -out:bin/VideoWallpaper.exe -win32icon:app.ico -win32manifest:app.manifest \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll \
  -r:$R/System.Runtime.Serialization.dll -r:$R/System.Xml.dll -r:$R/Microsoft.CSharp.dll *.cs
