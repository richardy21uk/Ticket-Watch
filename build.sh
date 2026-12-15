#!/bin/sh
# Builds TicketWatch.exe with Mono's C# compiler against the .NET Framework 4.8 reference assemblies.
# Usage: ./build.sh   -> out/TicketWatch.exe
set -e
A=/usr/lib/mono/4.8-api
OUT=out/TicketWatch.exe
mkdir -p "$(dirname "$OUT")"
SOUNDS=""
for f in src/sounds/*.wav; do n=$(basename "$f"); SOUNDS="$SOUNDS -resource:$f,TicketWatch.sounds.$n"; done
for f in src/lang/*.txt; do n=$(basename "$f"); SOUNDS="$SOUNDS -resource:$f,TicketWatch.lang.$n"; done
mcs -nostdlib -noconfig -target:winexe -platform:anycpu -optimize+ -langversion:7 \
  -r:$A/mscorlib.dll -r:$A/System.dll -r:$A/System.Core.dll -r:$A/System.Drawing.dll -r:$A/System.Windows.Forms.dll \
  -r:$A/System.Web.Extensions.dll -r:$A/System.IO.Compression.dll -r:$A/System.IO.Compression.FileSystem.dll \
  -r:$A/Microsoft.VisualBasic.dll \
  -win32icon:src/app.ico \
  -resource:src/grab.js,TicketWatch.grab.js -resource:src/pick.js,TicketWatch.pick.js \
  -resource:src/outline.js,TicketWatch.outline.js \
  $SOUNDS \
  -out:"$OUT" src/*.cs
echo "Built $OUT"
