#!/usr/bin/env python3
"""Outline of a C# file: types, "// ----" section markers and member signatures, each with its line number, so a
session can read only the lines it needs (sed -n '120,180p' file) instead of the whole file.

  python3 tools/outline.py src/Session.cs                 the whole outline
  python3 tools/outline.py src/Session.cs Snapshot Pause  only lines whose text contains one of the words
                                                          (case-insensitive), with the type each one is in
  python3 tools/outline.py --types src/*.cs               types only, for several files

Heuristic, not a parser: it reads declarations at the indentation of types and their members. Lambdas and local
functions are left out. Only the standard library.
"""
import re
import sys

TYPE = re.compile(r"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|unsafe|new)\s+)*(class|struct|interface|enum)\s+(\w+)")
MEMBER = re.compile(r"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|internal|private|protected|static|override|virtual|abstract|sealed|readonly|extern|unsafe|new|async|const|event)\s+)*[\w<>\[\],.?]+(?:<[^()]*>)?\s+(\w+)\s*(\(|=>|\{|=|;)")
CTOR = re.compile(r"^\s*(?:public|internal|private|protected|static)\s+(\w+)\s*\(")
SECTION = re.compile(r"^\s*//\s*-{3,}\s*(.*)$")
NOT_DECL = ("return", "if", "else", "var ", "new ", "throw", "yield", "using", "case", "foreach", "for ", "while", "lock", "await", "base", "this")
STRINGS = re.compile(r'@"(?:[^"]|"")*"|"(?:[^"\\]|\\.)*"|\'(?:[^\'\\]|\\.)*\'')


def code_of(line):
    """The line without string literals and // comments, for counting braces."""
    t = STRINGS.sub('""', line)
    k = t.find("//")
    return t if k < 0 else t[:k]


def outline(path, words=None, types_only=False):
    out = []
    stack = []   # [brace depth inside the type's body, qualified name, body entered yet]
    depth = 0
    in_block_comment = False
    with open(path, encoding="utf-8-sig", errors="replace") as f:
        lines = f.read().split("\n")
    for i, ln in enumerate(lines, 1):
        st = ln.strip()
        if in_block_comment:
            if "*/" in st:
                in_block_comment = False
            continue
        if st.startswith("/*") and "*/" not in st:
            in_block_comment = True
            continue
        if not st or st.startswith("///") or st.startswith("#"):
            continue
        indent = len(ln) - len(ln.lstrip())
        code = code_of(ln)
        while stack and stack[-1][2] and depth < stack[-1][0]:
            stack.pop()
        if stack and depth >= stack[-1][0]:
            stack[-1][2] = True
        body = stack[-1][0] if stack else None
        m = TYPE.match(code)
        if m:
            name = (stack[-1][1] + "." if stack else "") + m.group(2)
            out.append((i, indent, "%s %s" % (m.group(1), name), "type", ""))
            opens = code.count("{") - code.count("}")
            if opens > 0 or "{" not in code:
                stack.append([depth + 1, name, False])   # body starts at the next brace (this line or a later one)
        elif not types_only:
            s = SECTION.match(ln)
            if s and s.group(1):
                out.append((i, indent, "---- " + s.group(1).strip(), "section", stack[-1][1] if stack else ""))
            elif body is not None and depth == body and not st.startswith(NOT_DECL) and not st.startswith(("{", "}", "//", "[")):
                mm = MEMBER.match(code) or CTOR.match(code)
                if mm:
                    sig = re.sub(r"\s*(\{.*|=>.*)$", "", st) if "(" in st else re.sub(r"\s*(=[^=>].*|\{.*)$", "", st).rstrip(";")
                    if len(sig) > 150:
                        sig = sig[:147] + "..."
                    out.append((i, indent, sig, "member", stack[-1][1]))
        depth += code.count("{") - code.count("}")
    if words:
        lw = [w.lower() for w in words]
        out = [(i, ind, text + ("    [in %s]" % where if where else ""), kind, where)
               for i, ind, text, kind, where in out if any(w in text.lower() for w in lw)]
    return out


def main(argv):
    types_only = "--types" in argv
    args = [a for a in argv if a != "--types"]
    if not args:
        print(__doc__)
        return 2
    files = [a for a in args if a.endswith(".cs")]
    words = [a for a in args if not a.endswith(".cs")]
    for path in files:
        rows = outline(path, words, types_only)
        n = sum(1 for _ in open(path, encoding="utf-8-sig", errors="replace"))
        print("== %s (%d lines)" % (path, n))
        for i, ind, text, kind, _ in rows:
            try:
                print("%6d  %s%s" % (i, " " * min(ind, 12), text))
            except BrokenPipeError:
                return 0
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
