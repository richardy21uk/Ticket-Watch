#!/bin/sh
# Builds TicketWatch.exe with Mono's C# compiler against the .NET Framework 4.8 reference assemblies.
# Usage: ./build.sh            -> out/TicketWatch.exe (public build)
#        ./build.sh private [DIR] -> personal build: also compiles DIR/*.cs (default ./private, git-ignored) with PRIVATE_BUILD
set -e
A=/usr/lib/mono/4.8-api
EXTRA=""; DEF=""; OUT=out/TicketWatch.exe
if [ "$1" = "private" ]; then DEF="-define:PRIVATE_BUILD"; EXTRA="${2:-private}/*.cs"; OUT=out/private/TicketWatch.exe; fi
mkdir -p "$(dirname "$OUT")"
SOUNDS=""
for f in src/sounds/*.wav; do n=$(basename "$f"); SOUNDS="$SOUNDS -resource:$f,TicketWatch.sounds.$n"; done
mcs -nostdlib -noconfig -target:winexe -platform:anycpu -optimize+ -langversion:7 $DEF \
  -r:$A/mscorlib.dll -r:$A/System.dll -r:$A/System.Core.dll -r:$A/System.Drawing.dll -r:$A/System.Windows.Forms.dll \
  -r:$A/System.Web.Extensions.dll -r:$A/System.IO.Compression.dll -r:$A/System.IO.Compression.FileSystem.dll \
  -r:$A/Microsoft.VisualBasic.dll \
  -win32icon:src/app.ico \
  -resource:src/grab.js,TicketWatch.grab.js -resource:src/pick.js,TicketWatch.pick.js \
  -resource:src/outline.js,TicketWatch.outline.js \
  $SOUNDS \
  -out:"$OUT" src/*.cs $EXTRA
echo "Built $OUT"
