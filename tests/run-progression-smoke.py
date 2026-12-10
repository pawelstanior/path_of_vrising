#!/usr/bin/env python3
# Run real persistence/path source in an isolated .NET 8 console; never load the game.
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
from xml.sax.saxutils import escape

repo = Path(__file__).resolve().parents[1]
cache = Path.home() / ".cache"
cache.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(prefix="pov-progression-test-", dir=cache) as folder:
    scratch = Path(folder)
    files = ["PlayerProgress.cs", "ProgressionStorage.cs", "ProgressionService.cs", "WorldProgressionPath.cs"]
    links = "".join("<Compile Include=\"" + escape(str(repo / "Progression" / name)) + "\" />" for name in files)
    project = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework></PropertyGroup><ItemGroup>" + links + "</ItemGroup></Project>"
    (scratch / "Smoke.csproj").write_text(project)
    shutil.copyfile(repo / "tests" / "ProgressionSmokeTest.cs.txt", scratch / "Program.cs")
    env = {"HOME": str(Path.home()), "PATH": "/usr/bin:/bin", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    result = subprocess.run(["dotnet", "run", "--project", str(scratch / "Smoke.csproj"), "-c", "Release"], cwd=scratch, env=env)
    code = result.returncode
print("Isolated test directory removed.")
raise SystemExit(code)
