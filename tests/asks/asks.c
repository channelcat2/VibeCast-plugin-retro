// An emulator that emulates nothing. Its sound is what it was told about the buttons: at the left all of the first player at once, as the emulator of the
// PlayStation 2 asks for them, and at the right the same, asked for one by one. After them, how far L2 and R2 are pressed. ControllerTests looks whether they agree.
// Built with: cl /O1 /GS- /LD asks.c /link /NODEFAULTLIB /NOENTRY /OUT:asks_libretro.dll
#include <stddef.h>
#include <stdint.h>
#define API __declspec(dllexport)

typedef int16_t (*state_t)(unsigned port, unsigned device, unsigned index, unsigned id);
typedef size_t (*batch_t)(const int16_t* data, size_t frames);
typedef void (*poll_t)(void);
struct info { const char* name; const char* version; const char* endings; uint8_t path; uint8_t packed; };
struct av { unsigned width, height, most_wide, most_high; float aspect; double fps, rate; };

static state_t state;
static batch_t batch;
static poll_t poll;
static int16_t sound[1600];
int _fltused = 0; // Asked for wherever there are fractions, and otherwise in the library that is left out.

// With the option asks_channels it has sound for more than two speakers instead: 1000 at the first of them, 2000 at the second and so on.
typedef uint8_t (*environment_t)(unsigned what, void* data);
struct variable { const char* key; const char* value; };
struct multi { size_t (*whole)(const int16_t*, size_t, unsigned, unsigned); size_t (*real)(const float*, size_t, unsigned, unsigned); };
static environment_t environment;
static struct multi multi;
static int channels;
static int16_t whole[800 * 6];
static float real[800 * 8];
API void retro_set_environment(environment_t f) { environment = f; }
API void retro_set_video_refresh(void* f) {}
API void retro_set_audio_sample(void* f) {}
API void retro_set_audio_sample_batch(batch_t f) { batch = f; }
API void retro_set_input_poll(poll_t f) { poll = f; }
API void retro_set_input_state(state_t f) { state = f; }
API void retro_init(void) {}
API void retro_deinit(void) {}
API unsigned retro_api_version(void) { return 1; }
API void retro_get_system_info(struct info* i) { i->name = "Asks"; i->version = "1"; i->endings = "asks"; i->path = 1; i->packed = 0; }
API void retro_get_system_av_info(struct av* a) { a->width = a->most_wide = 320; a->height = a->most_high = 240; a->aspect = 0; a->fps = 60; a->rate = 48000; }
API void retro_set_controller_port_device(unsigned port, unsigned device) {}
API void retro_reset(void) {}
API size_t retro_serialize_size(void) { return 0; }
API uint8_t retro_serialize(void* to, size_t size) { return 0; }
API uint8_t retro_unserialize(const void* from, size_t size) { return 0; }
API void retro_cheat_reset(void) {}
API void retro_cheat_set(unsigned index, uint8_t on, const char* code) {}
API uint8_t retro_load_game(const void* game)
{
    struct variable v = { "asks_channels", 0 };
    channels = environment(15, &v) && v.value && environment(94 | 0x10000, &multi) ? v.value[0] - '0' : 2;
    return 1;
}
API uint8_t retro_load_game_special(unsigned kind, const void* game, size_t count) { return 0; }
API void retro_unload_game(void) {}
API unsigned retro_get_region(void) { return 0; }
API void* retro_get_memory_data(unsigned id) { return 0; }
API size_t retro_get_memory_size(unsigned id) { return 0; }
API void retro_run(void)
{
    int16_t all, each = 0;
    unsigned i;
    if (channels == 6) // As the Xbox: whole numbers, 5.1.
    {
        for (i = 0; i < 800 * 6; i++) whole[i] = (int16_t)((i % 6 + 1) * 1000);
        multi.whole(whole, 800, 6, 0x3F);
        return;
    }
    if (channels == 8) // As the PlayStation 3 can: fractions, 7.1.
    {
        for (i = 0; i < 800 * 8; i++) real[i] = (float)(i % 8 + 1) * 1000 / 32767;
        multi.real(real, 800, 8, 0x63F);
        return;
    }
    poll();
    all = state(0, 1, 0, 256);
    for (i = 0; i < 16; i++) if (state(0, 1, 0, i)) each |= (int16_t)(1 << i);
    for (i = 0; i < 1600; i += 2) { sound[i] = all; sound[i + 1] = each; }
    sound[2] = state(0, 5, 2, 12);
    sound[3] = state(0, 5, 2, 13);
    batch(sound, 800);
}
