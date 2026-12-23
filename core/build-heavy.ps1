# Builds the emulators that run in a program of their own, and that program: .\core\build-heavy.ps1 [dolphin] [pcsx2] [xenia] [player] [dosbox] [mac] [guard] [cemu]
# They need Visual Studio with C++ (the newest for dolphin and cemu, 2022 for the others), CMake and Ninja, which come with it.
# The sources go into core\build, each at a fixed version. All that is changed in them is in core\patches.
param([string[]]$Which = @('dolphin', 'pcsx2', 'xenia', 'player', 'dosbox', 'mac', 'guard', 'cemu'))
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$build = Join-Path $here 'build'
New-Item -ItemType Directory -Force $build | Out-Null

function Get-Source($name, $from, $commit) {
    $folder = Join-Path $build $name
    if (-not (Test-Path $folder)) {
        git clone --filter=blob:none --no-checkout $from $folder
        git -C $folder checkout $commit
        git -C $folder submodule update --init --recursive --depth 1
        $patch = Join-Path $here "patches\$name.patch"
        if (Test-Path $patch) {
            git -C $folder apply --ignore-whitespace $patch
            if ($LASTEXITCODE) { throw "The change to $name does not fit" }
        }
    }
    $folder
}

# Runs lines in the console of Visual Studio.
function Invoke-Compiler($version, [string[]]$lines) {
    $where = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $studio = & $where -version $version -latest -products * -property installationPath
    if (-not $studio) { throw "Visual Studio $version is not installed" }
    $file = Join-Path $build 'run.bat'
    @('@echo off', "call `"$studio\VC\Auxiliary\Build\vcvars64.bat`" >nul") + ($lines | ForEach-Object { "$_ || exit /b 1" }) | Set-Content $file -Encoding ascii
    cmd /c $file
    if ($LASTEXITCODE) { throw 'It did not build' }
}

if ($Which -contains 'dolphin') { # GameCube and Wii. GPL 2 or later.
    $from = Get-Source 'dolphin' 'https://github.com/libretro/dolphin.git' 'e322f66d9cca0396cdfa540878f6bac3beb0d1c5'
    Invoke-Compiler '[18.0,19.0)' @(
        "cmake -S `"$from`" -B `"$from\out`" -G Ninja -DCMAKE_BUILD_TYPE=Release -DLIBRETRO=ON -DENABLE_QT=OFF -DENABLE_TESTS=OFF -DCMAKE_POLICY_DEFAULT_CMP0091=NEW -DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded",
        "cmake --build `"$from\out`"")
    Copy-Item "$from\out\Binaries\dolphin_libretro.dll" $here
    # core\dolphin-emu\Sys is Data\Sys of the same source, without what only its own windows need.
}

if ($Which -contains 'pcsx2') { # PlayStation 2. GPL 3 or later.
    $from = Get-Source 'pcsx2' 'https://github.com/libretro/ps2.git' 'c2bee450175649a117eeae0435bb87a852a94ca4'
    Invoke-Compiler '[17.0,18.0)' @(
        "cmake -S `"$from`" -B `"$from\out`" -G Ninja -DCMAKE_BUILD_TYPE=Release -DLIBRETRO=ON",
        "cmake --build `"$from\out`"")
    Copy-Item "$from\out\libretro\pcsx2_libretro.dll" $here
}

if ($Which -contains 'xenia') { # Xbox 360. BSD. It needs Python as well.
    $from = Get-Source 'xenia' 'https://github.com/WizzardSK/xenia-libretro.git' 'a663297a9b0487c6c266b598d1eb697b63effb37'
    # The part of Microsoft's shader compiler that signs shaders goes into it.
    $dxc = Join-Path $build 'dxc'
    if (-not (Test-Path "$dxc\dxil.dll")) {
        New-Item -ItemType Directory -Force $dxc | Out-Null
        Invoke-WebRequest 'https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.9.2609/dxc_2026_09_29.zip' -OutFile "$dxc\dxc.zip"
        Expand-Archive "$dxc\dxc.zip" "$dxc\all" -Force
        Copy-Item "$dxc\all\bin\x64\dxil.dll" $dxc
    }
    $env:XENIA_LIBRETRO_DXIL = "$dxc\dxil.dll".Replace('\', '/')
    Push-Location $from
    try {
        python xenia-build.py build --config=Release --target=xenia-libretro
        if ($LASTEXITCODE) { throw 'It did not build' }
    } finally { Pop-Location }
    Copy-Item "$from\build\bin\Windows\Release\xenia_edge_libretro.dll" $here
}

if ($Which -contains 'player') { # The program they run in. It takes libretro.h from the source of the PlayStation 2.
    $from = Get-Source 'pcsx2' 'https://github.com/libretro/ps2.git' 'c2bee450175649a117eeae0435bb87a852a94ca4'
    Invoke-Compiler '[17.0,18.0)' @(
        "cl /nologo /std:c++20 /O2 /MT /EHsc /W3 /utf-8 /I `"$from\libretro\libretro-common\include`" /Fo:`"$build\player.obj`" /Fe:`"$here\retro_player.exe`" `"$here\player\player.cpp`" user32.lib avrt.lib d3d11.lib d3dcompiler.lib ole32.lib opengl32.lib gdi32.lib /link /STACK:16777216 /SUBSYSTEM:WINDOWS")
}

if ($Which -contains 'guard') { # What catches the failures of those that run inside of VibeCast.
    Invoke-Compiler '[17.0,18.0)' @(
        "cl /nologo /O2 /MT /W3 /utf-8 /LD /Fo:`"$build\guard.obj`" /Fe:`"$here\retro_guard.dll`" `"$here\guard\guard.c`" /link /IMPLIB:`"$build\guard.lib`" /NOEXP")
}

if ($Which -contains 'dosbox') { # DOS. GPL 2 or later. Runs inside of VibeCast, as those of build.sh do.
    $from = Get-Source 'dosbox-pure' 'https://codeberg.org/schelling/dosbox-pure.git' '9f829672c0260b2cf0171a2fd2a297ae85a7dc51'
    Invoke-Compiler '[17.0,18.0)' @("msbuild `"$from\dosbox_pure_libretro.vcxproj`" /m /nologo /v:minimal /p:Configuration=Release /p:Platform=x64 /p:PlatformToolset=v143")
    Copy-Item (Get-ChildItem $from -Recurse -Filter dosbox_pure_libretro.dll | Select-Object -First 1).FullName $here
}

if ($Which -contains 'mac') { # Macintosh. GPL 2 only, so it runs in the program for those of their own. Once as a Mac Plus and once as a Mac II.
    $from = Get-Source 'minivmac' 'https://github.com/ryandesign/minivmac.git' 'cee5685'
    # libretro.h is the one of DOSBox Pure.
    $dos = Get-Source 'dosbox-pure' 'https://codeberg.org/schelling/dosbox-pure.git' '9f829672c0260b2cf0171a2fd2a297ae85a7dc51'
    $both = 'GLOBGLUE', 'M68KITAB', 'MINEM68K', 'VIAEMDEV', 'IWMEMDEV', 'SCCEMDEV', 'RTCEMDEV', 'ROMEMDEV', 'SCSIEMDV', 'SONYEMDV', 'SCRNEMDV', 'MOUSEMDV'
    $own = @{ plus = 'KBRDEMDV', 'SNDEMDEV'; ii = 'VIA2EMDV', 'VIDEMDEV', 'ADBEMDEV', 'ASCEMDEV' }
    $lines = foreach ($model in 'plus', 'ii') {
        New-Item -ItemType Directory -Force "$build\mac\$model" | Out-Null
        $include = "/I `"$here\mac\$model`" /I `"$here\mac`" /I `"$from\src`""
        $files = (($both + $own[$model] | ForEach-Object { "`"$from\src\$_.c`"" }) + "`"$here\mac\mac.c`"" + "`"$here\mac\turn.c`"") -join ' '
        "cl /nologo /c /O2 /MT /W1 /utf-8 /FI own.h $include /Fo:`"$build\mac\$model\\`" $files"
        "cl /nologo /std:c++20 /O2 /MT /EHsc /W3 /utf-8 /LD /DMODEL=$model /I `"$here\mac`" /I `"$dos\libretro-common\include`" /Fo:`"$build\mac\$model\\`" /Fe:`"$here\minivmac_${model}_libretro.dll`" `"$here\mac\libretro.cpp`" `"$build\mac\$model\*.obj`" /link /DYNAMICBASE:NO /BASE:0x200000000 /IMPLIB:`"$build\mac\$model.lib`""
    }
    Invoke-Compiler '[17.0,18.0)' $lines
}

if ($Which -contains 'cemu') { # Wii U. MPL 2. vcpkg, which comes with it, gets and builds the libraries it needs. That takes long the first time.
    $from = Get-Source 'cemu' 'https://github.com/WizzardSK/cemu-libretro.git' 'a2c8664dd7710431222534cde3fb83cc348ee844'
    # By the newest, as vcpkg takes that one for the libraries, and the linker wants all from the same.
    Invoke-Compiler '[18.0,19.0)' @(
        "if not exist `"$from\dependencies\vcpkg\vcpkg.exe`" call `"$from\dependencies\vcpkg\bootstrap-vcpkg.bat`" -disableMetrics",
        "cmake -S `"$from`" -B `"$from\out`" -G Ninja -DCMAKE_BUILD_TYPE=Release -DENABLE_LIBRETRO=ON -DENABLE_WXWIDGETS=OFF -DENABLE_DISCORD_RPC=OFF -DENABLE_CUBEB=OFF `"-DVCPKG_INSTALL_OPTIONS=--clean-after-build`"",
        "cmake --build `"$from\out`" --target cemu_libretro")
    # GitHub takes no file over 100 MB, so it is kept packed.
    Compress-Archive (Get-ChildItem "$from\bin" -Recurse -Filter cemu_libretro.dll | Select-Object -First 1).FullName "$here\cemu_libretro.zip" -Force
}
