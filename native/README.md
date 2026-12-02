# Native libraries

## sfizz (recorded guitar tones)

`osx/libsfizz.dylib` — [sfizz](https://github.com/sfztools/sfizz) 1.2.3, an SFZ sample player (BSD-2-Clause, see
`osx/LICENSE-sfizz.txt`), built as a universal library (Apple Silicon + Intel). The official macOS release only
contains an Intel build, so it was built from the release sources:

```bash
cmake -S sfizz-1.2.3 -B build -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES="arm64;x86_64" \
  -DCMAKE_OSX_DEPLOYMENT_TARGET=12.0 -DSFIZZ_RENDER=OFF -DSFIZZ_SHARED=ON -DSFIZZ_GIT_SUBMODULE_CHECK=OFF \
  -DENABLE_LTO=OFF -DCMAKE_CXX_FLAGS="-Wno-missing-template-arg-list-after-template-kw"
cmake --build build --target sfizz_shared -j 8
strip -x build/library/lib/libsfizz.1.2.3.dylib
install_name_tool -id @rpath/libsfizz.dylib build/library/lib/libsfizz.1.2.3.dylib
```

The app copies it next to its executable. If it is missing (or on Windows, until a `sfizz.dll` is added), only the
synthesised tones are offered.

## Guitar recordings

Not in git (about 45 MB). The recorded tones look for the [Meta Open Sound](https://github.com/facebookincubator/Meta-open-sound)
instruments (CC0) `meta-steel-guitar` and `meta-nylon-guitar` (the folders from `systems/instruments/`) in:

1. `Samples/` next to the app,
2. `Everpoint.app/Contents/Resources/Samples/` (tools/publish_mac.sh puts them there),
3. `~/Library/Application Support/Everpoint/Samples/` (Windows: `%LocalAppData%\Everpoint\Samples\`).
