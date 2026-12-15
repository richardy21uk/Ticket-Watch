#!/bin/sh
# Runs the C# unit tests (Mono) and the page-reader tests (Node + jsdom).
set -e
cd "$(dirname "$0")/.."
A=/usr/lib/mono/4.8-api
mkdir -p out/tests
SOUNDS=""
for f in src/sounds/*.wav; do n=$(basename "$f"); SOUNDS="$SOUNDS -resource:$f,TicketWatch.sounds.$n"; done
for f in src/lang/*.txt; do n=$(basename "$f"); SOUNDS="$SOUNDS -resource:$f,TicketWatch.lang.$n"; done
mcs -out:out/tests/tests.exe -main:TicketWatch.Tests -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Web.Extensions.dll \
  -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:$A/Microsoft.VisualBasic.dll -r:System.Xml.dll \
  -resource:src/grab.js,TicketWatch.grab.js -resource:src/pick.js,TicketWatch.pick.js -resource:src/outline.js,TicketWatch.outline.js $SOUNDS \
  src/*.cs tests/Tests.cs
mono out/tests/tests.exe
mcs -out:out/tests/cfg.exe -r:System.Web.Extensions.dll -r:System.Windows.Forms.dll tests/cfg.cs src/TicketParser.cs src/Sites.cs src/Lang.cs
mono out/tests/cfg.exe tests/js/cfg.json
python3 tests/lang_strings.py
cd tests/js && npm install --silent && npm test
