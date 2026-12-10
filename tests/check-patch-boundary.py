#!/usr/bin/env python3
# Static regression guard: does not execute Harmony or IL2CPP.
from pathlib import Path
p = Path(__file__).resolve().parents[1]
s = (p / 'Plugin.cs').read_text(encoding='utf-8-sig')
assert '.PatchAll(' not in s, 'Assembly-wide PatchAll installs server hooks on the client'
server, client = s.split('if (isServer)', 1)[1].split('else', 1)
assert 'ServerProgression.Initialize' in server
assert 'ExperienceHud.Initialize' not in server
assert 'CommandRegistry.RegisterAll' in server
assert server.count('PatchDeclared(') == 7
assert 'ServerProgression.Initialize' not in client
assert 'ExperienceHud.Initialize' in client
assert client.split('void PatchDeclared')[0].count('PatchDeclared(') == 2
assert 'AccessTools.DeclaredMethod' in s
assert 'VRisingServer' in s
print('PASS: explicit server/client registration boundary and declared-only target guard (static, not runtime).')
