# Reference assemblies

These four DLLs are **unmodified** copies of files from the official osu!lazer
**2026.1223.1-lazer** Windows x64 package (Velopack `osulazer-full.nupkg`,
`lib/app/` directory; package SHA-256
`ebac3e41070d9387cef3ac55624cf4b03cabc9038e221b1fbae77a3988f6d818`).

They are referenced at compile time only (`<Private>false</Private>` in
`src/OsuAutoTap/OsuAutoTap.csproj`) and are **never** copied to the hook output
or shipped in the release zip. At runtime the hook binds to the assemblies
already loaded by osu!lazer.

| File | SHA-256 |
| --- | --- |
| `osu.Game.dll` | `6fe2dc1e275782823d0da8770abe40b2db59f3ce9c330dbad3afe4ab38ee3771` |
| `osu.Game.Rulesets.Osu.dll` | `d7dbc4b616a2be4bdbcad2f90406ebfa443fe9f8623c69c27f4d768580f15b0e` |
| `osu.Framework.dll` | `4d6ded3720aa9a2e3329e7a27ddef5862ead7686d2335db0e216f6ee512ef358` |
| `osuTK.dll` | `7a19d933e8cddb1d18c8d7a464aaa74b2587d1361a1c65d83a01eda289944731` |

osu!lazer is Copyright (c) 2025 ppy Pty Ltd <contact@ppy.sh> and licensed
under the MIT Licence (https://github.com/ppy/osu); a copy of that licence is
kept alongside these files in `refs/LICENCE`. They are included only so the
hook can be built against the exact game version it targets.
