#!/bin/bash
# Builds the emulator of the Xbox, core/xemu_libretro.dll. GPL 2.
# Runs inside the image that xemu itself is built in for Windows (ghcr.io/xemu-project/xemu-win64-toolchain-gcc:sha-18018f1), with a folder for the work:
#   docker run --rm -v "$PWD/core/build:/work" -v "$PWD/core/build-xemu.sh:/build.sh" ghcr.io/xemu-project/xemu-win64-toolchain-gcc:sha-18018f1 bash /build.sh
# The result is then in core/build.
set -e; export TAR_OPTIONS=--no-same-owner
git config --global --add safe.directory "*"
cd /work
if [ ! -f /opt/glslang/lib/libSPIRV-Tools.a ]; then
[ -d glslang ] || git clone --quiet --depth 1 -b 15.4.0 https://github.com/KhronosGroup/glslang.git
cd glslang; python3 update_glslang_sources.py
${CROSSPREFIX}cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=/opt/glslang -DBUILD_SHARED_LIBS=OFF -DENABLE_OPT=ON -DENABLE_GLSLANG_BINARIES=OFF -DGLSLANG_TESTS=OFF -DBUILD_TESTING=OFF -DSPIRV_SKIP_TESTS=ON -DSPIRV_SKIP_EXECUTABLES=ON -DSPIRV_TOOLS_BUILD_STATIC=ON
${CROSSPREFIX}cmake --build build -j32; ${CROSSPREFIX}cmake --install build
cd /opt/glslang/lib; [ -f libSPIRV-Tools.a ] || cp libSPIRV-Tools-static.a libSPIRV-Tools.a
cp -a /opt/glslang/lib/*.a "$(dirname "$(${CROSSPREFIX}gcc -print-file-name=libkernel32.a)")/"
fi
cd /work; [ -d xemu ] || git clone --quiet --filter=blob:none https://github.com/WizzardSK/xemu-libretro.git xemu
cd xemu; git checkout -q bd8d32c7ca8e721abc2d362e17d90f4dea0a448b
# With OpenGL the picture was taken before the game had handled the refresh, so it came one refresh late, or twice. Now it waits as it does with Vulkan.
grep -q '^        wait_for_vblank_handled();' ui/libretro.c || sed -i 's/^        GLuint tex = nv2a_get_framebuffer_surface();/        wait_for_vblank_handled();\n&/' ui/libretro.c; [ $(grep -c '^        wait_for_vblank_handled();' ui/libretro.c) = 1 ]
# The first of the two sound processors writes a block in eight parts, and the second reads a block at every eighth. Which part it was is not in a saved state,
# and neither is the count of samples that games read, so after loading one the second mostly read a block that was half written, and all sound had a seam 187 times a second. Now it is kept in registers
# that games can not reach. For states without it the second starts again right when a block is full.
python3 - << 'SOUND'
def change(path, pairs):
    text = open(path).read()
    if 'part_unknown' in text: return
    for old, new in pairs:
        assert text.count(old) == 1, old
        text = text.replace(old, new)
    open(path, 'w').write(text)
apu = 'hw/xbox/mcpx/apu/'
change(apu + 'apu_int.h', [('    int ep_frame_div;\n', '    int ep_frame_div;\n    bool part_unknown;\n')])
change(apu + 'apu.c', [
    ('            dsp_sync_to_vm(d->ep.dsp);\n        }\n', '            dsp_sync_to_vm(d->ep.dsp);\n        }\n        d->regs[1] = 0x45500001;\n        d->regs[2] = d->ep_frame_div;\n'),
    ('            dsp_sync_from_vm(d->ep.dsp);\n        }\n', """            dsp_sync_from_vm(d->ep.dsp);
        }
        if (d->regs[1] == 0x45500001) {
            d->ep_frame_div = d->regs[2];
            d->part_unknown = false;
        }
"""),
    ('    mcpx_apu_reset_locked(d);\n    qemu_mutex_unlock(&d->lock);\n    return 0;', '    mcpx_apu_reset_locked(d);\n    d->part_unknown = true;\n    qemu_mutex_unlock(&d->lock);\n    return 0;')])
change(apu + 'dsp/gp_ep.c', [
    ('        d->ep_frame_div = 0; /* FIXME', '        d->part_unknown = false;\n        d->ep_frame_div = 0; /* FIXME'),
    ('static void gp_scratch_rw(', """/* A state saved without the part: the GP hands the EP its samples in blocks
 * of 32, side by side, and the EP takes eight at once. So the EP is to run
 * when the GP has just finished a group of eight, or it reads a group that is
 * half old and half new, and that is a robotic sound. */
static unsigned gp_blocks[8];

static void find_part(MCPXAPUState *d)
{
    static int last = -1, steady;
    int part = -1, kinds = 0;
    for (int i = 0; i < 8; i++) {
        if (gp_blocks[i]) {
            part = i;
            kinds++;
        }
    }
    memset(gp_blocks, 0, sizeof(gp_blocks));
    if (kinds != 1) {
        last = -1;
        steady = 0;
        return;
    }
    steady = part == (last + 1) % 8 && last >= 0 ? steady + 1 : 0;
    last = part;
    if (steady == 4) {
        d->ep_frame_div = (d->ep_frame_div | 7) + 1 + (part + 1) % 8;
        d->part_unknown = false;
        last = -1;
        steady = 0;
    }
}

static void gp_scratch_rw("""),
    ("""    scatter_gather_rw(d, d->regs[NV_PAPU_GPSADDR], d->regs[NV_PAPU_GPSMAXSGE],
                      ptr, addr, len, dir);
""", """    if (dir && d->part_unknown && len == NUM_SAMPLES_PER_FRAME * 4 && addr % len == 0) {
        gp_blocks[addr / len % 8]++;
    }
    scatter_gather_rw(d, d->regs[NV_PAPU_GPSADDR], d->regs[NV_PAPU_GPSMAXSGE],
                      ptr, addr, len, dir);
"""),
    ('    /* Run EP */\n', '    if (d->part_unknown) {\n        find_part(d);\n    }\n\n    /* Run EP */\n')])
SOUND
ver=$(sed -n "s/^project('dsp56300', version: '\(.*\)')/\1/p" subprojects/dsp56300/meson.build); a=dsp56300-$ver-x86_64-pc-windows-gnu.tar.gz
[ -f subprojects/dsp56300/$a ] || python3 -c "import sys, urllib.request; urllib.request.urlretrieve(sys.argv[1], sys.argv[2])" https://github.com/mborgerson/dsp56300/releases/download/v$ver/$a subprojects/dsp56300/$a
export AR=$CROSSAR
./configure --extra-cflags="-DXBOX=1 -Wno-error -I/opt/glslang/include" --extra-ldflags="-L/opt/glslang/lib" --target-list=i386-softmmu --cross-prefix=$CROSSPREFIX --static -Dlibretro=true
ninja -C build xemu_libretro.dll
cp build/xemu_libretro.dll /work/; ${CROSSPREFIX}strip --strip-unneeded /work/xemu_libretro.dll; ls -la /work/*.dll; ${CROSSPREFIX}objdump -p /work/xemu_libretro.dll | grep 'DLL Name' | sort -u
echo BUILT
