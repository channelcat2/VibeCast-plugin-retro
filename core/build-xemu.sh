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
# Six channels, for whoever asks for them with the option xemu_audio_channels. The console is then set to Dolby Digital, as in its dashboard. The games' first
# sound processor hands the second one six channels to encode: left, center, right, left and right behind, and the bass. Each is 256 samples, in two halves by turns.
# The program that encodes never ends here, which stopped every game at its first sound. Nobody needs it: the channels are taken before it, and it is no longer run.
python3 - << 'SIX'
def change(path, pairs):
    text = open(path).read()
    if 'six_' in text: return
    for old, new in pairs:
        assert text.count(old) == 1, old
        text = text.replace(old, new)
    open(path, 'w').write(text)
apu = 'hw/xbox/mcpx/apu/'
change(apu + 'dsp/gp_ep.c', [
    ('static const int16_t ep_silence[256][2] = { 0 };\n', """static const int16_t ep_silence[256][2] = { 0 };

/* Six channels were asked for, the EP is at its endless encoder, and what the
 * GP made for it: left, right, center, bass, left and right behind. */
bool six_wanted;
bool six_there;
int16_t six_frame[256][6];
#define SIX_AT 0x10000
#define SIX_HALF 0x400
#define SIX_MOST_RUNS 3000 /* Of 1000 cycles: more than three times what the EP has for one block */
static uint32_t six_blocks[2][12][256];
"""),
    ('static uint32_t circular_scatter_gather_rw(', """static void six_take(MCPXAPUState *d)
{
    static const uint8_t place[6] = { 0, 2, 1, 4, 5, 3 };
    static int now, half;
    if (d->regs[NV_PAPU_EPSMAXSGE] < (SIX_AT + 12 * SIX_HALF - 1) / TARGET_PAGE_SIZE) {
        return;
    }
    now ^= 1;
    scatter_gather_rw(d, d->regs[NV_PAPU_EPSADDR], d->regs[NV_PAPU_EPSMAXSGE],
                      (uint8_t *)six_blocks[now], SIX_AT, sizeof(six_blocks[now]), false);
    /* The half that changed since the last time is the one that is ready. In
     * silence none does, and they still take turns. */
    bool changed[2] = { false, false };
    for (int i = 0; i < 12; i++) {
        changed[i % 2] |= memcmp(six_blocks[0][i], six_blocks[1][i], SIX_HALF) != 0;
    }
    half = changed[0] != changed[1] ? changed[1] : !half;
    for (int c = 0; c < 6; c++) {
        const uint32_t *from = six_blocks[now][c * 2 + half];
        for (int i = 0; i < 256; i++) {
            six_frame[i][place[c]] = (int32_t)(from[i] << 8) >> 16;
        }
    }
    /* For whoever has two speakers, as the EP does it in stereo. */
    for (int i = 0; i < 256; i++) {
        for (int side = 0; side < 2; side++) {
            int sum = six_frame[i][side] + (six_frame[i][2] + six_frame[i][4 + side]) * 181 / 256;
            d->monitor.frame_buf[i][side] = MIN(MAX(sum, -32768), 32767);
        }
    }
}

static uint32_t circular_scatter_gather_rw("""),
    ('        d->ep_frame_div = 0; /* FIXME', '        six_there = false;\n        d->ep_frame_div = 0; /* FIXME'),
    ('        if (d->ep_frame_div % 8 == 0) {\n', """        if (d->ep_frame_div % 8 == 0 && six_there) {
            six_take(d);
        } else if (d->ep_frame_div % 8 == 0) {
"""),
    ('            dsp_set_cycle_count(d->ep.dsp, 0);\n            do {\n                dsp_run(d->ep.dsp, 1000);\n', """            dsp_set_cycle_count(d->ep.dsp, 0);
            int runs = 0;
            do {
                dsp_run(d->ep.dsp, 1000);
                if (++runs > SIX_MOST_RUNS) {
                    six_there = true;
                    break;
                }
""")])
change(apu + 'monitor.c', [
    ('static volatile uint32_t apu_ring_wp = 0;\n', """static volatile uint32_t apu_ring_wp = 0;
/* Beside each frame its six channels, when it has them. */
extern bool six_wanted, six_there;
extern int16_t six_frame[256][6];
static int16_t six_ring[LIBRETRO_APU_RING_FRAMES][6];
static bool six_has[LIBRETRO_APU_RING_FRAMES];
int libretro_audio_pull_six(int16_t *stereo, int16_t *six, int max_frames, bool *has);
"""),
    ('int libretro_audio_pull(int16_t *out_buf, int max_frames)\n{', """/* As below, and the six channels too. Only as many as are of one kind. */
int libretro_audio_pull_six(int16_t *stereo, int16_t *six, int max_frames, bool *has)
{
    uint32_t rp = qatomic_read(&apu_ring_rp) / 2;
    int there = MIN(libretro_audio_ring_frames(), max_frames), n = 0;
    *has = there > 0 && six_has[rp];
    while (n < there && six_has[(rp + n) % LIBRETRO_APU_RING_FRAMES] == *has) {
        memcpy(six + n * 6, six_ring[(rp + n) % LIBRETRO_APU_RING_FRAMES], 12);
        n++;
    }
    return libretro_audio_pull(stereo, n);
}

int libretro_audio_pull(int16_t *out_buf, int max_frames)
{"""),
    ('        apu_ring[wp + 1] = fb[i][1];\n', """        apu_ring[wp + 1] = fb[i][1];
        six_has[wp / 2] = six_wanted && six_there;
        memcpy(six_ring[wp / 2], six_frame[i], 12);
""")])
change(apu + 'apu.c', [
    ('static int mcpx_apu_pre_load(', '/* Of what is loaded nobody knows yet whether it has six channels. */\nextern bool six_there;\n\nstatic int mcpx_apu_pre_load('),
    ('    d->part_unknown = true;\n', '    d->part_unknown = true;\n    six_there = false;\n')])
change('ui/libretro.c', [
    ('static retro_audio_sample_batch_t audio_batch_cb = NULL;\n', """static retro_audio_sample_batch_t audio_batch_cb = NULL;
/* Six channels: see six_take in gp_ep.c. The call is number 94 of libretro. */
extern bool six_wanted;
struct six_calls { size_t (*whole)(const int16_t *, size_t, unsigned, unsigned); size_t (*parts)(const float *, size_t, unsigned, unsigned); };
static struct six_calls six_to;
"""),
    ('    uint32_t sum = cpu_to_le32(eeprom_checksum(user, sizeof(user)));\n', """    if (six_wanted) {
        *(uint32_t *)(user + 0x98 - EEPROM_USER_SECTION) = cpu_to_le32(0x00010002); /* Surround, Dolby Digital */
    }
    uint32_t sum = cpu_to_le32(eeprom_checksum(user, sizeof(user)));
"""),
    ('    var.key = "xemu_audio_thread";\n', """    var.key = "xemu_audio_channels";
    var.value = NULL;
    if (!emu_initialized) {
        six_wanted = environ_cb && environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &var) && var.value && !strcmp(var.value, "5.1")
            && environ_cb(94 | RETRO_ENVIRONMENT_EXPERIMENTAL, &six_to) && six_to.whole;
    }

    var.key = "xemu_audio_thread";
"""),
    ('        int frames = libretro_audio_pull(audio_buf, want);\n', """        if (six_wanted) {
            extern int libretro_audio_pull_six(int16_t *stereo, int16_t *six, int max_frames, bool *has);
            int16_t six[801 * 6];
            int done = 0;
            bool has = false;
            while (done < want) {
                bool of;
                int n = libretro_audio_pull_six(audio_buf, six, want - done, &of);
                if (n > 0) {
                    has = of;
                } else {
                    n = want - done;
                    memset(audio_buf, 0, (size_t)n * 4);
                    memset(six, 0, (size_t)n * 12);
                }
                if (audio_mute_left > 0) {
                    memset(six, 0, (size_t)n * 12);
                    audio_start_mute(audio_buf, n);
                }
                if (has) {
                    six_to.whole(six, n, 6, 0x3f);
                } else {
                    audio_batch_cb(audio_buf, n);
                }
                done += n;
            }
            return;
        }
        int frames = libretro_audio_pull(audio_buf, want);
""")])
SIX
ver=$(sed -n "s/^project('dsp56300', version: '\(.*\)')/\1/p" subprojects/dsp56300/meson.build); a=dsp56300-$ver-x86_64-pc-windows-gnu.tar.gz
[ -f subprojects/dsp56300/$a ] || python3 -c "import sys, urllib.request; urllib.request.urlretrieve(sys.argv[1], sys.argv[2])" https://github.com/mborgerson/dsp56300/releases/download/v$ver/$a subprojects/dsp56300/$a
export AR=$CROSSAR
./configure --extra-cflags="-DXBOX=1 -Wno-error -I/opt/glslang/include" --extra-ldflags="-L/opt/glslang/lib" --target-list=i386-softmmu --cross-prefix=$CROSSPREFIX --static -Dlibretro=true
ninja -C build xemu_libretro.dll
cp build/xemu_libretro.dll /work/; ${CROSSPREFIX}strip --strip-unneeded /work/xemu_libretro.dll; ls -la /work/*.dll; ${CROSSPREFIX}objdump -p /work/xemu_libretro.dll | grep 'DLL Name' | sort -u
echo BUILT
