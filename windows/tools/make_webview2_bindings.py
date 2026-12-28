#!/usr/bin/env python3
"""Writes C# bindings for WebView2 from Microsoft's own WebView2.h.

usage: make_webview2_bindings.py path/to/WebView2.h Out.cs

The official .NET wrapper needs COM features that ahead-of-time compiled programs do not have.
These bindings call the same interfaces through plain function pointers. The order of the methods
comes from the header, so nothing here is typed in by hand.
"""
import re
import sys

src = open(sys.argv[1], encoding="utf-8", errors="replace").read()

PLAIN = {
    "HRESULT": "int", "ULONG": "uint", "BOOL": "int", "INT32": "int", "INT": "int", "int": "int", "UINT32": "uint", "UINT": "uint",
    "INT64": "long", "UINT64": "ulong", "double": "double", "LPCWSTR": "char*", "LPWSTR": "char*", "HWND": "nint",
    "HANDLE": "nint", "HCURSOR": "nint", "EventRegistrationToken": "long", "REFIID": "Guid*", "void": "void", "IStream": "void",
    "IUnknown": "void", "IDataObject": "void", "VARIANT": "void", "RECT": "RECT", "POINT": "POINT", "BYTE": "byte",
    "DWORD": "uint", "POINTL": "POINT", "WPARAM": "nuint", "LPARAM": "nint", "WCHAR": "char", "LONGLONG": "long",
    "BSTR": "char*", "DISPID": "int", "LCID": "uint", "WORD": "ushort", "DISPPARAMS": "void", "EXCEPINFO": "void", "ITypeInfo": "void",
    "LPOLESTR": "char*", "IDispatch": "void", "FILETIME": "long",
}
out = ["// Written by tools/make_webview2_bindings.py from Microsoft's WebView2.h. Do not edit.",
       "#nullable disable", "#pragma warning disable", "using System;", "using System.Runtime.CompilerServices;", "namespace WebView2;", "public interface IComType { static abstract Guid IID { get; } }", ""]

enums = {}
for m in re.finditer(r"typedef\s*(?:/\*.*?\*/)?\s*(?:public)?\s*enum\s+(COREWEBVIEW2_\w+)\s*\{(.*?)\}\s*\1;", src, re.S):
    name, body = m.groups()
    items, prev = [], None
    body = re.sub(r"/\*.*?\*/", "", body, flags=re.S)
    for part in filter(None, (p.strip() for p in body.split(","))):
        key, _, value = (s.strip() for s in part.partition("="))
        value = re.sub(r"\(\s*(COREWEBVIEW2_\w+)\s*\+\s*1\s*\)", r"\1 + 1", value) if value else (f"{prev} + 1" if prev else "0")
        prev = key
        items.append((key, value))
    enums[name] = items
for name, items in enums.items():
    if name in {n for n in PLAIN}:
        continue
    out.append(f"public enum {name} : int\n{{")
    out += [f"    {k} = unchecked((int)({v}))," for k, v in items]
    out.append("}")

structs = {}
for m in re.finditer(r"typedef struct (COREWEBVIEW2_\w+)\s*\{(.*?)\}\s*\1;", src, re.S):
    structs[m.group(1)] = re.findall(r"(\w+)\s+(\w+);", m.group(2))
for name, fields in structs.items():
    out.append(f"public struct {name} {{ " + " ".join(f"public {PLAIN[t]} {f};" for t, f in fields) + " }")

iids = {}
for m in re.finditer(r'MIDL_INTERFACE\("([0-9a-fA-F-]+)"\)\s*(\w+) :', src):
    iids[m.group(2)] = m.group(1)

vtbls = re.findall(r"typedef struct (\w+)Vtbl\s*\{(.*?)\}\s*\1Vtbl;", src, re.S)
known = {n for n, _ in vtbls}


def cs_type(text):
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    text = re.sub(r"\b(_COM_Outptr_|const|__RPC_\w+|_In_|_Out_|struct|enum)\b", " ", text)
    stars = text.count("*")
    word = re.findall(r"\w+", text)[0]
    if word in enums or word in structs:
        base = word
    elif word in known:
        base = word
    else:
        base = PLAIN[word]
    return base + "*" * stars


out.append("public struct RECT { public int left, top, right, bottom; }")
out.append("public struct POINT { public int x, y; }")
for name, body in vtbls:
    if not name.startswith("ICoreWebView2"):
        continue
    out.append(f"public unsafe struct {name} : IComType\n{{\n    public void** vt;")
    out.append(f'    public static Guid IID => new("{iids[name]}");')
    body = re.sub(r"DECLSPEC_XFGVIRT\([^)]*\)", "", body)
    methods = re.findall(r"(HRESULT|ULONG|void)\s*\(\s*STDMETHODCALLTYPE \*(\w+)\s*\)\s*\((.*?)\);", body, re.S)
    for slot, (ret, method, args) in enumerate(methods):
        args = re.sub(r"/\*.*?\*/", " ", args, flags=re.S)
        params = []
        for a in args.split(",")[1:]:
            a = a.strip()
            m = re.match(r"(.*?)(\w+)\s*(\[\s*\])?$", a, re.S)
            params.append((cs_type(m.group(1) + ("*" if m.group(3) else "")), m.group(2)))
        sig = ", ".join(f"{t} {n}_" for t, n in params)
        types = "".join(f", {t}" for t, _ in params)
        call = "".join(f", {n}_" for _, n in params)
        r = PLAIN[ret]
        out.append(f"    public {r} {method}({sig}) => ((delegate* unmanaged[Stdcall]<void*{types}, {r}>)vt[{slot}])(Unsafe.AsPointer(ref this){call});")
    out.append("}")
open(sys.argv[2], "w", newline="\n").write("\n".join(out) + "\n")
print(f"{len(enums)} enums, {len(vtbls)} interfaces")
