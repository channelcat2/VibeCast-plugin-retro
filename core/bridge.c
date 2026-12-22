/*
 * The game of the Nintendo 64 runs on a stack of its own, a fiber, and calls whoever shows it from there. .NET must only be called on the stack
 * that its thread began with. So each of those calls first goes back to that one, is made there, and then the game goes on.
 * Included by libretro.c of mupen64plus-libretro-nx, in front of retro_set_video_refresh. See build.sh.
 */
static struct
{
    int kind;
    unsigned a, b, c, d;
    const void *p;
    size_t n;
    int64_t result;
} ask;

#include <windows.h>

static bool gave_up;
static retro_video_refresh_t real_video;
static retro_input_poll_t real_poll;
static retro_input_state_t real_input;
static retro_audio_sample_batch_t real_audio;
static retro_environment_t real_environ;
static retro_hw_get_current_framebuffer_t real_framebuffer;
static retro_hw_get_proc_address_t real_address;

/* How many lines the console sends to the television just now: 240, or 288 in Europe, and twice as many when they alternate. The picture that is drawn is always equally high. */
#ifdef _WIN32
__declspec(dllexport)
#endif
int retro_console_lines(void)
{
    const uint32_t *vi = g_dev.vi.regs;
    return ((vi[VI_V_SYNC_REG] & 0x3ff) > 550 ? 288 : 240) << (vi[VI_STATUS_REG] >> 6 & 1);
}

static void answer(void)
{
    switch (ask.kind)
    {
        case 1: real_video(ask.p, ask.a, ask.b, ask.n); break;
        case 2: real_poll(); break;
        case 3: ask.result = real_input(ask.a, ask.b, ask.c, ask.d); break;
        case 4: ask.result = (int64_t)real_audio((const int16_t*)ask.p, ask.n); break;
        case 5: ask.result = real_environ(ask.a, (void*)ask.p); break;
        case 6: ask.result = (int64_t)real_framebuffer(); break;
        case 7: ask.result = (int64_t)real_address((const char*)ask.p); break;
    }
    ask.kind = 0;
}

static int64_t call_home(int kind)
{
    ask.kind = kind;
    if (game_thread && co_active() == game_thread) co_switch(retro_thread);
    else answer();
    return ask.result;
}

__attribute__((noreturn)) void game_gave_up(void);

/* A game that makes the emulator reach for memory that isn't there ends as well, and doesn't take the program with it. */
static DWORD runs_on;
static void *guard;
static LONG CALLBACK stumbles(EXCEPTION_POINTERS *e)
{
    DWORD code = e->ExceptionRecord->ExceptionCode;
    if (GetCurrentThreadId() != runs_on || gave_up || code != EXCEPTION_ACCESS_VIOLATION && code != EXCEPTION_ILLEGAL_INSTRUCTION && code != EXCEPTION_INT_DIVIDE_BY_ZERO && code != EXCEPTION_PRIV_INSTRUCTION)
        return EXCEPTION_CONTINUE_SEARCH;
    e->ContextRecord->Rip = (DWORD64)game_gave_up;
    e->ContextRecord->Rsp = ((e->ContextRecord->Rsp - 256) & ~(DWORD64)15) - 8;
    return EXCEPTION_CONTINUE_EXECUTION;
}

/* Into the game, until it is done with this picture. */
static void enter_game(void)
{
    if (gave_up) return;
    /* Only while the game runs: nothing of this may be left behind when the emulator is unloaded. */
    guard = AddVectoredExceptionHandler(1, stumbles);
    for (;;)
    {
        runs_on = GetCurrentThreadId();
        co_switch(game_thread);
        runs_on = 0;
        if (ask.kind) answer();
        else break;
        if (gave_up) break;
    }
    RemoveVectoredExceptionHandler(guard);
}

/* Where the recompiler would end the whole program, because a game runs through what is no code. Only the game ends, and never goes on. */
void game_gave_up(void)
{
    gave_up = true;
    ask.a = RETRO_ENVIRONMENT_SHUTDOWN;
    ask.p = NULL;
    for (;;) call_home(5);
}

static void bridge_video(const void *data, unsigned width, unsigned height, size_t pitch) { ask.p = data; ask.a = width; ask.b = height; ask.n = pitch; call_home(1); }
static void bridge_poll(void) { call_home(2); }
static int16_t bridge_input(unsigned port, unsigned device, unsigned index, unsigned id) { ask.a = port; ask.b = device; ask.c = index; ask.d = id; return (int16_t)call_home(3); }
static size_t bridge_audio(const int16_t *data, size_t frames) { ask.p = data; ask.n = frames; return (size_t)call_home(4); }
static uintptr_t bridge_framebuffer(void) { return (uintptr_t)call_home(6); }
static retro_proc_address_t bridge_address(const char *name) { ask.p = name; return (retro_proc_address_t)call_home(7); }
static void nobody_listens(enum retro_log_level level, const char *text, ...) { (void)level; (void)text; }

static bool bridge_environ(unsigned what, void *data)
{
    bool yes;
    if (what == RETRO_ENVIRONMENT_GET_LOG_INTERFACE) { ((struct retro_log_callback*)data)->log = nobody_listens; return true; }
    ask.a = what;
    ask.p = data;
    yes = call_home(5) != 0;
    if (yes && what == RETRO_ENVIRONMENT_SET_HW_RENDER)
    {
        struct retro_hw_render_callback *hw = (struct retro_hw_render_callback*)data;
        real_framebuffer = hw->get_current_framebuffer;
        real_address = hw->get_proc_address;
        hw->get_current_framebuffer = bridge_framebuffer;
        hw->get_proc_address = bridge_address;
    }
    return yes;
}
