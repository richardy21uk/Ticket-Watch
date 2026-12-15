#!/usr/bin/env python3
"""Finds every phrase TicketWatch shows (L.T / L.F calls, plus a few lists translated where they're shown)
and checks each src/lang/<code>.txt has a translation with the same {0} placeholders.

  python3 tests/lang_strings.py            -> check (exit 1 on problems)
  python3 tests/lang_strings.py --list     -> print the English phrases, one per line (escaped)
"""
import glob, os, re, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
STR = r'"(?:[^"\\\n]|\\.)*"'
CONCAT = STR + r'(?:\s*\+\s*' + STR + r')*'

def unquote(lit):
    """C# regular string literal(s) joined by + -> the actual text."""
    out = ""
    for part in re.findall(STR, lit):
        body, i, s = part[1:-1], 0, ""
        while i < len(body):
            c = body[i]
            if c == "\\":
                n = body[i + 1]; i += 2
                if n == "n": s += "\n"
                elif n == "t": s += "\t"
                elif n == "r": s += "\r"
                elif n == "u": s += chr(int(body[i:i + 4], 16)); i += 4
                else: s += n
                continue
            s += c; i += 1
        out += s
    return out

def escape(s):
    return s.replace("\\", "\\\\").replace("\t", "\\t").replace("\r", "").replace("\n", "\\n")

def phrases():
    found = []
    def add(s):
        if s and s not in found and re.search(r"[A-Za-z]", s): found.append(s)
    for path in sorted(glob.glob(os.path.join(ROOT, "src", "*.cs"))):
        src = open(path, encoding="utf-8").read()
        for m in re.finditer(r'\bL\.[TF]\(\s*(' + CONCAT + r')\s*[,)]', src): add(unquote(m.group(1)))
        # translated where they're shown: check failures, page names, sounds, site hints / names, support-centre labels and cities
        for m in re.finditer(r'CheckResult\.Fail\(\s*(?:\w+\s*\?\s*)?(' + CONCAT + r')(?:\s*:\s*(' + CONCAT + r'))?', src):
            add(unquote(m.group(1)))
            if m.group(2): add(unquote(m.group(2)))
        for m in re.finditer(r'\bAddPage\(\s*(' + STR + r')', src): add(unquote(m.group(1)))
        if path.endswith("TicketParser.cs"):   # Describe() picks L.F or L.English as f(...)
            for m in re.finditer(r'\bf\(\s*(' + CONCAT + r')\s*,', src): add(unquote(m.group(1)))
        if path.endswith("Sound.cs"):
            for m in re.finditer(r'new KeyValuePair<string, string>\(\s*' + STR + r'\s*,\s*(' + STR + r')\)', src): add(unquote(m.group(1)))
        if path.endswith("Sites.cs"):
            for m in re.finditer(r'\bHint\s*=\s*(' + CONCAT + r')', src): add(unquote(m.group(1)))
            for m in re.finditer(r'new SupportCentre\(\s*' + STR + r'\s*,\s*(' + STR + r')\s*,\s*(' + STR + r')', src):
                add(unquote(m.group(1))); add(unquote(m.group(2)))
            add("Any other site...")
    add("unknown error")
    return found

def parse(path):
    d = {}
    for line in open(path, encoding="utf-8").read().split("\n"):
        line = line.rstrip("\r")
        if not line or line.startswith("#") or "\t" not in line: continue
        en, tr = line.split("\t", 1)
        d[en] = tr
    return d

def holes(s): return sorted(re.findall(r"\{\d+\}", s))

def main():
    ps = phrases()
    if "--list" in sys.argv:
        for p in ps: print(escape(p))
        return 0
    wanted = set(escape(p) for p in ps)
    bad = 0
    files = sorted(glob.glob(os.path.join(ROOT, "src", "lang", "*.txt")))
    for f in files:
        d, code = parse(f), os.path.basename(f)[:-4]
        missing = [p for p in wanted if p not in d]
        wrong = [p for p in wanted if p in d and holes(p) != holes(d[p])]
        empty = [p for p in wanted if p in d and not d[p].strip()]
        stale = [k for k in d if k not in wanted]
        for kind, items in (("missing", missing), ("placeholders differ", wrong), ("empty", empty)):
            for p in sorted(items)[:15]: print("%s: %s: %s" % (code, kind, p))
            bad += len(items)
        if stale: print("%s: %d unused line(s), e.g. %s" % (code, len(stale), stale[0]))
    print("%d phrases, %d language files, %d problems" % (len(ps), len(files), bad))
    return 1 if bad or len(files) < 21 else 0

if __name__ == "__main__": sys.exit(main())
