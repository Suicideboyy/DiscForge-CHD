#!/usr/bin/env python3
"""Build the DEV staging application without touching production versions/2.7.0.

Mirrors fontes/build.ps1 publish/copy steps into versions/DEV.staging/application
without creating release archives or writing versions/<version>.
"""
from __future__ import annotations

import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]


def run(cmd, cwd=None, timeout=600):
    print("+", " ".join(str(c) for c in cmd), flush=True)
    cp = subprocess.run([str(c) for c in cmd], cwd=str(cwd or REPO), timeout=timeout)
    if cp.returncode != 0:
        raise RuntimeError(f"command failed ({cp.returncode}): {' '.join(str(c) for c in cmd)}")


def main() -> int:
    dotnet = shutil.which("dotnet")
    if not dotnet:
        print("dotnet not found in PATH (global.json requires SDK 10.0.405)", file=sys.stderr)
        return 2
    staging = REPO / "versions/DEV.staging"
    if staging.exists():
        shutil.rmtree(staging)
    portable = staging / "application"
    app = portable / "app"
    docs = portable / "documentation"
    for d in (app, docs / "pt-BR", portable / "licenses"):
        d.mkdir(parents=True, exist_ok=True)
    run([dotnet, "publish", REPO / "fontes/DiscForge-CHD.csproj", "-c", "Release", "-r", "win-x64",
         "--self-contained", "true", "-o", app, "-p:RestoreLockedMode=true", "-p:DiscForgeStage=DEV",
         "-p:DebugType=None", "-p:DebugSymbols=false"])
    run([dotnet, "publish", REPO / "BuildTools/Launcher/Launcher.csproj", "-c", "Release", "-o", app,
         "-p:DebugType=None", "-p:DebugSymbols=false"])
    run([dotnet, "build", REPO / "BuildTools/HostPatcher/HostPatcher.csproj", "-c", "Release", "-v", "quiet"])
    runtime = json.loads((app / "DiscForge-CHD.runtimeconfig.json").read_text(encoding="utf-8-sig"))
    runtime_version = runtime["runtimeOptions"]["includedFrameworks"][0]["version"]
    dotnet_root = Path(dotnet).resolve().parent
    template = dotnet_root / "packs/Microsoft.NETCore.App.Host.win-x64" / runtime_version / "runtimes/win-x64/native/apphost.exe"
    if not template.is_file():
        raise RuntimeError(f"apphost template missing: {template}")
    host_dll = REPO / "BuildTools/HostPatcher/bin/Release/net10.0/HostPatcher.dll"
    run([dotnet, host_dll, template, portable / "DiscForge-CHD.exe", "app/DiscForge.Launcher.dll",
         app / "DiscForge.Launcher.exe"])
    shutil.copy2(REPO / "USER-GUIDE.txt", portable / "USER-GUIDE.txt")
    for name in ("README.md", "USER-GUIDE.txt", "COMPATIBILITY.md", "THIRD-PARTY.md"):
        shutil.copy2(REPO / "docs/pt-BR" / name, docs / "pt-BR" / name)
    shutil.copy2(REPO / "docs" / "COMPATIBILITY.md", docs / "COMPATIBILITY.md")
    for name in ("CHANGELOG.txt", "THIRD-PARTY.md"):
        shutil.copy2(REPO / name, docs / name)
    for p in (REPO / "fontes/licenses").iterdir():
        if p.is_file():
            shutil.copy2(p, portable / "licenses" / p.name)
    for notice in dotnet_root.iterdir():
        if notice.is_file() and (notice.name.lower().startswith("license") or notice.name.lower().startswith("third.party.notices")):
            shutil.copy2(notice, portable / "licenses" / ("dotnet-" + notice.name))
    assets = json.loads((REPO / "fontes/obj/project.assets.json").read_text(encoding="utf-8"))
    for package_root in assets.get("packageFolders", {}):
        for name, lib in assets.get("libraries", {}).items():
            if lib.get("type") != "package":
                continue
            location = Path(package_root) / lib["path"]
            if not location.is_dir():
                continue
            for notice in location.iterdir():
                if notice.is_file() and any(x in notice.name.lower() for x in ("license", "notice", "third-party", "thirdparty")):
                    target = portable / "licenses" / (name.replace("/", "-") + "-" + notice.name)
                    shutil.copy2(notice, target)
    files = [p for p in portable.rglob("*") if p.is_file()]
    total = sum(p.stat().st_size for p in files)
    print(f"RUNTIME_VERSION={runtime_version}")
    print(f"BUILD_OK files={len(files)} bytes={total} port={portable}")
    for required in ("DiscForge-CHD.exe", "app/DiscForge.Launcher.dll", "app/DiscForge-CHD.dll",
                     "licenses/COMPONENTS.json", "licenses/SBOM.json", "licenses/MAME-NOTICE.txt"):
        if not (portable / required).is_file():
            raise RuntimeError(f"staging missing {required}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
