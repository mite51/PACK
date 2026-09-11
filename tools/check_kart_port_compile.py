"""Compile current kart code with Unity's last resolved references, without opening the Editor.

This checks C# and API compatibility only. It does not import assets or run native physics.
Run after the project has been imported once; outputs stay under ignored UNITY_PACK/Temp.
"""
from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[1] / "UNITY_PACK"
editor = Path("C:/Program Files/Unity/Hub/Editor/6000.5.6f1/Editor/Data")
dotnet = editor / "DotNetSdk/dotnet.exe"
csc = next((editor / "DotNetSdk/sdk").glob("*/Roslyn/bincore/csc.dll"))
output = root / "Temp/KartPortCompile"
output.mkdir(parents=True, exist_ok=True)
for name, folder in [("PhysX5ForUnity", None), ("Assembly-CSharp", "Scripts"), ("Assembly-CSharp-Editor", "Editor")]:
    candidates = list((root / "Library/Bee/artifacts").glob(f"*E.dag/{name}.rsp"))
    source = max(candidates, key=lambda p: p.stat().st_mtime)
    lines = []
    for line in source.read_text(encoding="utf-8-sig").splitlines():
        if line.startswith(("-out:", "-refout:", "/additionalfile:", "-analyzer:")):
            continue
        if folder and line.startswith('"Assets/PACK/KartTest/') and line.endswith('.cs"'):
            continue
        if line.startswith('"') and line.endswith('.cs"') and not (root / line.strip('"')).exists():
            continue
        if name.endswith("Editor") and line.startswith('-r:') and ('Assembly-CSharp.dll' in line or 'Assembly-CSharp.ref.dll' in line):
            line = f'-r:"{output / "Assembly-CSharp.dll"}"'
        if name != "PhysX5ForUnity" and line.startswith('-r:') and ('/PhysX5ForUnity.dll' in line or '/PhysX5ForUnity.ref.dll' in line):
            line = f'-r:"{output / "PhysX5ForUnity.dll"}"'
        lines.append(line)
    if folder:
        lines += [f'"{p}"' for p in sorted((root / f"Assets/PACK/KartTest/{folder}").rglob("*.cs"))]
    lines.append(f'-out:"{output / (name + ".dll")}"')
    response = output / (name + ".rsp")
    response.write_text("\n".join(lines), encoding="utf-8")
    result = subprocess.run([str(dotnet), str(csc), "@" + str(response)], cwd=root)
    if result.returncode:
        raise SystemExit(result.returncode)
print("Runtime and Editor C# compiled against installed Unity references.")
