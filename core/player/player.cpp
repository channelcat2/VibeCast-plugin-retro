// SPDX-License-Identifier: GPL-2.0-or-later
// Runs one emulator in a program of its own, for the plugin.
//
// The emulators of the later consoles write machine code while they run, catch their own faults and start threads that they don't always end. In here
// that can't disturb VibeCast, and when one crashes only the game is gone. There is no window: pictures, sound and buttons go through shared memory.
//
//   player <name of the memory> <number of the program that wants it>
//
// The plugin fills in the head, sets "go" and waits for "done". src/Apart.cs is the other side, and has the same head.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define HAVE_D3D11
#include <windows.h>
#include <avrt.h>
#include <immintrin.h>
#include <d3d11_1.h>
#include <d3d12.h>
#include <d3dcompiler.h>
#include <GL/gl.h>
#include <wrl/client.h>
#include <algorithm>
#include <array>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <map>
#include <mutex>
#include <string>
#include <vector>
#include <libretro.h>
#include <libretro_d3d.h>
using Microsoft::WRL::ComPtr;

enum Order { Load = 1, Run, Save, Restore, Reset, Disc, Options, Close, Fetch };
constexpr int Players = 5, SoundRoom = 1 << 17, LogRoom = 1 << 14, TextRoom = 1 << 15, KeyRoom = 512;
struct Head
{
    // From the plugin.
    int32_t order, argument;
    int32_t held[Players];
    float sticks[Players][4];
    float points[Players][2]; // Where each points at the screen, from -1 to 1.
    float triggers[Players][2]; // How far L2 and R2 are pressed, from 0 to 1. At 0 only the bits of "held" count.
    int32_t fast, blind; // Nobody looks at this picture.
    int32_t onCard; // The picture can stay on the graphics card, where the plugin takes it from.
    int32_t devices[Players];
    int32_t mouse[4]; // How far to the right and down, and its two buttons. For a touch screen, where it is in the whole picture and whether it is touched.
    uint32_t keys[KeyRoom / 32]; // A bit for each key that is down.
    uint64_t stateSize;
    char text[TextRoom]; // For Load: library, game, saves, system. Then, as for Options, names and values. A 0 after each, and one more at the end.
    // From here.
    int32_t good, ended, pictures, width, height, discs, disc, rate;
    double fps, card; // And how many seconds of this order went by waiting for the graphics card.
    float aspect;
    float shakes[Players][2];
    int32_t stays; // The last picture is on the graphics card, at "place". An order for Fetch brings it here.
    uint64_t place;
    int64_t read; // When the game last asked for the buttons of the first player.
    int32_t sounds; // In pairs.
    int16_t sound[SoundRoom];
    int32_t channels; // 2, or 6 from an emulator with real surround: front left and right, middle, bass, rear left and right.
    char log[LogRoom];
};
constexpr size_t DataAt = 1 << 20;
static_assert(sizeof(Head) <= DataAt);
static Head* head;
static uint8_t* data_; // Pictures, from the uppermost line on with blue first, and states.
static size_t room;

static std::mutex lock_; // Some of the emulators call from other threads.
static std::string said;
static std::vector<int16_t> heard;
static unsigned channels = 2; // Of what was heard.
static std::map<std::string, std::string> options;
static std::string saves, systems;
static bool optionsNew;
static int format; // 0 has 15 bits for a point, 1 has 32 and 2 has 16.
static retro_hw_render_callback drawing;
static bool draws, plainCard;
static bool seats; // It is told who has a controller, also while a game runs. It has seven places.
static retro_disk_control_callback changer;
static HMODULE library;
static ComPtr<ID3D11Device> device;
static ComPtr<ID3D11DeviceContext> context;
static ComPtr<ID3D11Texture2D> reading;
static D3D11_TEXTURE2D_DESC readingIs;
static retro_hw_render_interface_d3d11 shown;
static ComPtr<ID3D11Texture2D> given; // The picture for the plugin, and who may use it just now.
static ComPtr<IDXGIKeyedMutex> turn;
static ComPtr<ID3D11Query> drawn;
static D3D11_TEXTURE2D_DESC givenIs;
static uint64_t place;
static ComPtr<ID3D11Texture2D> lent; // The picture of an emulator that draws with Direct3D 12, opened here.
static ID3D12Resource* lentIs;
static D3D12_RESOURCE_DESC lentHow;

static void Tell(const std::string& what)
{
    std::lock_guard g(lock_);
    if (said.size() + what.size() + 2 < LogRoom) said += what + "\n";
}

static void Log(retro_log_level level, const char* text, ...)
{
    static const bool everything = GetEnvironmentVariableA("RETRO_PLAYER_LOG", nullptr, 0) > 0; // To look for mistakes.
    if (level < RETRO_LOG_ERROR && !everything) return;
    char all[2048];
    va_list a;
    va_start(a, text);
    vsnprintf(all, sizeof all, text, a);
    va_end(a);
    std::string s = all;
    while (!s.empty() && (s.back() == '\n' || s.back() == '\r')) s.pop_back();
    if (!s.empty()) Tell(s);
}

static bool Shake(unsigned port, retro_rumble_effect which, uint16_t strength)
{
    if (port < Players) head->shakes[port][which == RETRO_RUMBLE_STRONG ? 0 : 1] = strength / 65535.0f;
    return port < Players;
}

static void Measure(const retro_system_av_info& i) { head->fps = i.timing.fps; head->rate = (int)(i.timing.sample_rate + 0.5); head->aspect = i.geometry.aspect_ratio; }

static bool Card()
{
    if (device) return true;
    const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    // Another thread may make shaders and textures meanwhile.
    if (FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels + plainCard, 2 - plainCard, D3D11_SDK_VERSION, &device, nullptr, &context))) return false;
    ComPtr<IDXGIDevice> card;
    if (SUCCEEDED(device.As(&card))) card->SetGPUThreadPriority(7);
    return true;
}

// Emulators that draw with Direct3D 12 have a card and a queue of their own, and lend us each finished picture. Without a queue in here they know that.
// This is retro_hw_render_interface_d3d12 of RetroArch.
struct Twelve
{
    retro_hw_render_interface_type type;
    unsigned version;
    void* handle;
    ID3D12Device* device;
    ID3D12CommandQueue* queue;
    pD3DCompile compile;
    D3D12_RESOURCE_STATES state;
    void (*setTexture)(void*, ID3D12Resource*, DXGI_FORMAT);
};
static void Lend(void*, ID3D12Resource* texture, DXGI_FORMAT)
{
    auto how = texture->GetDesc();
    if (lent && texture == lentIs && how.Width == lentHow.Width && how.Height == lentHow.Height && how.Format == lentHow.Format) return;
    lent.Reset();
    lentIs = texture; lentHow = how;
    ComPtr<ID3D12Device> theirs;
    ComPtr<ID3D11Device1> ours;
    HANDLE handle = nullptr;
    if (FAILED(texture->GetDevice(IID_PPV_ARGS(&theirs))) || FAILED(device.As(&ours)) || FAILED(theirs->CreateSharedHandle(texture, nullptr, GENERIC_ALL, nullptr, &handle))) return;
    ours->OpenSharedResource1(handle, IID_PPV_ARGS(&lent));
    CloseHandle(handle);
}

// OpenGL, for those that draw with nothing else we have. It wants a window, which nobody ever sees.
typedef HGLRC (WINAPI *CreateContext)(HDC, HGLRC, const int*);
typedef void (APIENTRY *MakeSome)(GLsizei, GLuint*);
typedef void (APIENTRY *BindOne)(GLenum, GLuint);
typedef void (APIENTRY *Attach)(GLenum, GLenum, GLenum, GLuint, GLint);
typedef void (APIENTRY *AttachBuffer)(GLenum, GLenum, GLenum, GLuint);
typedef void (APIENTRY *StoreBuffer)(GLenum, GLenum, GLsizei, GLsizei);
typedef void (APIENTRY *FillBuffer)(GLenum, ptrdiff_t, const void*, GLenum);
typedef void* (APIENTRY *MapBuffer)(GLenum, ptrdiff_t, ptrdiff_t, GLbitfield);
typedef GLboolean (APIENTRY *UnmapBuffer)(GLenum);
constexpr GLenum FrameBuffer = 0x8D40, ReadFrameBuffer = 0x8CA8, RenderBuffer = 0x8D41, PackBuffer = 0x88EB;
static HDC canvas;
static HGLRC gl;
static GLuint sheet, packed; // What it draws on, and where that is read from.
static ptrdiff_t packedSize;
static BindOne bindFrame, bindBuffer;
static FillBuffer fillBuffer;
static MapBuffer mapBuffer;
static UnmapBuffer unmapBuffer;

static retro_proc_address_t FindGl(const char* name)
{
    auto f = (void*)wglGetProcAddress(name);
    if (!f || (intptr_t)f == -1 || (intptr_t)f <= 3) f = (void*)GetProcAddress(GetModuleHandleW(L"opengl32"), name); // The oldest ones are only there.
    return (retro_proc_address_t)f;
}
static uintptr_t Sheet() { return sheet; }

static bool OpenGl(retro_hw_render_callback* d)
{
    if (!gl)
    {
        auto window = CreateWindowExW(0, L"STATIC", L"", WS_POPUP, 0, 0, 16, 16, nullptr, nullptr, nullptr, nullptr);
        canvas = GetDC(window);
        PIXELFORMATDESCRIPTOR p = { sizeof p, 1, PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER, PFD_TYPE_RGBA, 32 };
        p.cDepthBits = 24; p.cStencilBits = 8;
        if (!SetPixelFormat(canvas, ChoosePixelFormat(canvas, &p), &p)) return false;
        auto first = wglCreateContext(canvas); // Only somebody with a context can ask for a newer one.
        wglMakeCurrent(canvas, first);
        const int wanted[] = { 0x2091, (int)d->version_major, 0x2092, (int)d->version_minor, 0x9126, 1, 0 };
        if (auto create = (CreateContext)wglGetProcAddress("wglCreateContextAttribsARB")) gl = create(canvas, nullptr, wanted);
        wglMakeCurrent(canvas, gl);
        wglDeleteContext(first);
        if (!gl) return false;
    }
    d->get_proc_address = FindGl;
    d->get_current_framebuffer = Sheet;
    return true;
}

/// Something to draw on, as large as its pictures can become.
static void MakeSheet(unsigned w, unsigned h)
{
    GLuint colour, depth;
    glGenTextures(1, &colour);
    glBindTexture(GL_TEXTURE_2D, colour);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    glTexImage2D(GL_TEXTURE_2D, 0, 0x8058, w, h, 0, GL_RGBA, GL_UNSIGNED_BYTE, nullptr);
    glBindTexture(GL_TEXTURE_2D, 0);
    bindFrame = (BindOne)FindGl("glBindFramebuffer");
    bindBuffer = (BindOne)FindGl("glBindBuffer");
    fillBuffer = (FillBuffer)FindGl("glBufferData");
    mapBuffer = (MapBuffer)FindGl("glMapBufferRange");
    unmapBuffer = (UnmapBuffer)FindGl("glUnmapBuffer");
    ((MakeSome)FindGl("glGenFramebuffers"))(1, &sheet);
    ((MakeSome)FindGl("glGenRenderbuffers"))(1, &depth);
    ((MakeSome)FindGl("glGenBuffers"))(1, &packed);
    ((BindOne)FindGl("glBindRenderbuffer"))(RenderBuffer, depth);
    ((StoreBuffer)FindGl("glRenderbufferStorage"))(RenderBuffer, 0x88F0, w, h);
    bindFrame(FrameBuffer, sheet);
    ((Attach)FindGl("glFramebufferTexture2D"))(FrameBuffer, 0x8CE0, GL_TEXTURE_2D, colour, 0);
    ((AttachBuffer)FindGl("glFramebufferRenderbuffer"))(FrameBuffer, 0x821A, RenderBuffer, depth);
    bindFrame(FrameBuffer, 0);
}

static double Now()
{
    static const double one = [] { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return 1.0 / f.QuadPart; }();
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    return t.QuadPart * one;
}

static bool FromGl(unsigned w, unsigned h)
{
    ptrdiff_t size = (ptrdiff_t)w * h * 4;
    bindFrame(ReadFrameBuffer, sheet);
    glReadBuffer(0x8CE0);
    bindBuffer(PackBuffer, packed);
    if (packedSize < size) fillBuffer(PackBuffer, packedSize = size, nullptr, 0x88E1);
    glPixelStorei(GL_PACK_ALIGNMENT, 4);
    glPixelStorei(GL_PACK_ROW_LENGTH, 0);
    glReadPixels(0, 0, w, h, GL_BGRA_EXT, GL_UNSIGNED_BYTE, nullptr);
    auto since = Now();
    auto from = (const uint8_t*)mapBuffer(PackBuffer, 0, size, 1);
    head->card += Now() - since;
    if (from)
    {
        for (unsigned y = 0; y < h; y++) memcpy(data_ + (size_t)(drawing.bottom_left_origin ? h - 1 - y : y) * w * 4, from + (size_t)y * w * 4, (size_t)w * 4);
        unmapBuffer(PackBuffer);
    }
    bindBuffer(PackBuffer, 0);
    bindFrame(ReadFrameBuffer, 0);
    return from != nullptr;
}

// ---- Sound for more than two speakers, as RetroArch takes it since 2026 ----

constexpr unsigned AudioMulti = 94 | RETRO_ENVIRONMENT_EXPERIMENTAL;
struct Multi
{
    size_t(RETRO_CALLCONV* whole)(const int16_t* data, size_t frames, unsigned channels, unsigned layout);
    size_t(RETRO_CALLCONV* real)(const float* data, size_t frames, unsigned channels, unsigned layout);
};

static int16_t Sample(int16_t v) { return v; }
static int16_t Sample(float v) { return (int16_t)std::clamp(v * 32767.f, -32768.f, 32767.f); }

/// The bits of "layout" say which speakers there are, in the order of Windows. What goes to more than one pair at the rear becomes one pair.
template <class T> static size_t RETRO_CALLCONV Wide(const T* data, size_t frames, unsigned count, unsigned layout)
{
    std::lock_guard g(lock_);
    if (channels == 2)
    {
        // What came before this was stereo.
        std::vector<int16_t> before;
        for (size_t i = 0; i + 1 < heard.size(); i += 2) before.insert(before.end(), { heard[i], heard[i + 1], 0, 0, 0, 0 });
        heard.swap(before);
        channels = 6;
    }
    if (heard.size() + frames * 6 > SoundRoom) return frames;
    int place[32];
    unsigned known = 0;
    for (int bit = 0; bit < 32 && known < std::min(count, 32u); bit++) if (layout >> bit & 1)
        place[known++] = bit < 4 ? bit : bit == 4 || bit == 9 ? 4 : bit == 5 || bit == 10 ? 5 : -1;
    bool four = (layout & 0x630) == 0x630;
    for (size_t i = 0; i < frames; i++, data += count)
    {
        int all[6] = {};
        for (unsigned c = 0; c < known; c++) if (place[c] >= 0) all[place[c]] += four && place[c] >= 4 ? Sample(data[c]) * 7 / 10 : Sample(data[c]);
        for (int v : all) heard.push_back((int16_t)std::clamp(v, -32768, 32767));
    }
    return frames;
}

static bool Environment(unsigned what, void* data)
{
    switch (what)
    {
        case RETRO_ENVIRONMENT_GET_CAN_DUPE: *(bool*)data = true; return true;
        case RETRO_ENVIRONMENT_SHUTDOWN: head->ended = 1; return true;
        case RETRO_ENVIRONMENT_GET_SYSTEM_DIRECTORY: *(const char**)data = systems.c_str(); return true;
        case RETRO_ENVIRONMENT_GET_SAVE_DIRECTORY: *(const char**)data = saves.c_str(); return true;
        case RETRO_ENVIRONMENT_SET_PIXEL_FORMAT: format = *(int*)data; return format == 1 || format == 2;
        case RETRO_ENVIRONMENT_SET_DISK_CONTROL_INTERFACE:
        case RETRO_ENVIRONMENT_SET_DISK_CONTROL_EXT_INTERFACE: changer = *(retro_disk_control_callback*)data; return true; // The second is the same with more after it.
        case RETRO_ENVIRONMENT_GET_PREFERRED_HW_RENDER: *(retro_hw_context_type*)data = RETRO_HW_CONTEXT_D3D11; return true;
        case RETRO_ENVIRONMENT_SET_HW_RENDER:
        {
            auto d = (retro_hw_render_callback*)data;
            if (d->context_type == RETRO_HW_CONTEXT_OPENGL_CORE ? !OpenGl(d) : (d->context_type != RETRO_HW_CONTEXT_D3D11 && d->context_type != RETRO_HW_CONTEXT_D3D12) || !Card()) return false;
            drawing = *d;
            return draws = true;
        }
        case RETRO_ENVIRONMENT_SET_HW_SHARED_CONTEXT: return true; // Ours is only used while the emulator has its turn.
        case RETRO_ENVIRONMENT_GET_HW_RENDER_INTERFACE:
            if (!device || gl) return false;
            if (drawing.context_type == RETRO_HW_CONTEXT_D3D12)
            {
                static Twelve twelve = { RETRO_HW_RENDER_INTERFACE_D3D12, 1, &twelve, nullptr, nullptr, D3DCompile, D3D12_RESOURCE_STATE_COPY_SOURCE, Lend };
                *(void**)data = &twelve;
                return true;
            }
            shown = {};
            shown.interface_type = RETRO_HW_RENDER_INTERFACE_D3D11;
            shown.interface_version = RETRO_HW_RENDER_INTERFACE_D3D11_VERSION;
            shown.handle = &shown;
            shown.device = device.Get();
            shown.context = context.Get();
            shown.featureLevel = device->GetFeatureLevel();
            shown.D3DCompile = D3DCompile;
            *(void**)data = &shown;
            return true;
        case AudioMulti: *(Multi*)data = { Wide<int16_t>, Wide<float> }; return true;
        case RETRO_ENVIRONMENT_GET_VARIABLE:
        {
            auto v = (retro_variable*)data;
            auto found = v->key ? options.find(v->key) : options.end();
            v->value = found == options.end() ? nullptr : found->second.c_str();
            return v->value != nullptr;
        }
        case RETRO_ENVIRONMENT_SET_VARIABLES:
            // What can be set, as "What it is; the usual|another". Whatever nobody chose is as usual.
            for (auto v = (const retro_variable*)data; v->key; v++)
                if (v->value && !options.count(v->key))
                    if (auto at = strstr(v->value, "; ")) options[v->key] = std::string(at + 2, strcspn(at + 2, "|"));
            return true;
        case RETRO_ENVIRONMENT_GET_VARIABLE_UPDATE: *(bool*)data = optionsNew; optionsNew = false; return true;
        case RETRO_ENVIRONMENT_GET_RUMBLE_INTERFACE: ((retro_rumble_interface*)data)->set_rumble_state = Shake; return true;
        case RETRO_ENVIRONMENT_GET_LOG_INTERFACE: ((retro_log_callback*)data)->log = Log; return true;
        case RETRO_ENVIRONMENT_SET_SYSTEM_AV_INFO: Measure(*(retro_system_av_info*)data); return true;
        case RETRO_ENVIRONMENT_SET_GEOMETRY: head->aspect = ((retro_game_geometry*)data)->aspect_ratio; return true;
        case RETRO_ENVIRONMENT_GET_FASTFORWARDING: *(bool*)data = head->fast != 0; return true;
        default: return false;
    }
}

/// The same for points with 10 bits for each colour, which become the nearest with 8.
static void Tens(const uint8_t* from, size_t pitch, unsigned w, unsigned h)
{
    static const auto nearest = [] { std::array<uint8_t, 1024> all; for (int i = 0; i < 1024; i++) all[i] = (uint8_t)((i * 255 + 511) / 1023); return all; }();
    for (unsigned y = 0; y < h; y++, from += pitch)
    {
        auto p = (const uint32_t*)from;
        auto to = (uint32_t*)data_ + (size_t)y * w;
        for (unsigned x = 0; x < w; x++) to[x] = 0xFF000000 | nearest[p[x] & 1023] << 16 | nearest[p[x] >> 10 & 1023] << 8 | nearest[p[x] >> 20 & 1023];
    }
}

/// Copies lines of points with red first, or with blue first, to where the plugin looks.
static void Lines(const uint8_t* from, size_t pitch, unsigned w, unsigned h, bool red)
{
    for (unsigned y = 0; y < h; y++, from += pitch)
    {
        auto to = (uint32_t*)data_ + (size_t)y * w;
        if (!red) { memcpy(to, from, (size_t)w * 4); continue; }
        auto p = (const uint32_t*)from;
        unsigned x = 0;
        for (auto swap = _mm_setr_epi8(2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15); x + 4 <= w; x += 4)
            _mm_storeu_si128((__m128i*)(to + x), _mm_shuffle_epi8(_mm_loadu_si128((const __m128i*)(p + x)), swap));
        for (; x < w; x++) to[x] = (p[x] & 0xFF00FF00) | (p[x] & 0xFF) << 16 | (p[x] >> 16 & 0xFF);
    }
}

static bool Red(DXGI_FORMAT f) { return f == DXGI_FORMAT_R8G8B8A8_UNORM || f == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB || f == DXGI_FORMAT_R8G8B8A8_TYPELESS; }

/// Leaves the picture on the graphics card, in a texture that the plugin can open. A fine picture has 18 MB, and in memory it would be copied three times.
static bool Hand(ID3D11Texture2D* texture, const D3D11_TEXTURE2D_DESC& is, unsigned w, unsigned h)
{
    auto format = is.Format == DXGI_FORMAT_R10G10B10A2_UNORM ? is.Format : Red(is.Format) ? DXGI_FORMAT_R8G8B8A8_UNORM : DXGI_FORMAT_B8G8R8A8_UNORM;
    if (is.SampleDesc.Count > 1 || is.Format == DXGI_FORMAT_B8G8R8X8_UNORM) return false; // Those can't be copied as they are.
    if (!given || givenIs.Width != w || givenIs.Height != h || givenIs.Format != format)
    {
        given.Reset(); turn.Reset(); place = 0;
        givenIs = { w, h, 1, 1, format, { 1, 0 }, D3D11_USAGE_DEFAULT, D3D11_BIND_SHADER_RESOURCE, 0, D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX };
        ComPtr<IDXGIResource> resource;
        HANDLE handle = nullptr;
        if (FAILED(device->CreateTexture2D(&givenIs, nullptr, &given)) || FAILED(given.As(&turn)) || FAILED(given.As(&resource)) || FAILED(resource->GetSharedHandle(&handle))) { given.Reset(); turn.Reset(); return false; }
        place = (uint64_t)handle;
    }
    if (!drawn)
    {
        D3D11_QUERY_DESC q = { D3D11_QUERY_EVENT, 0 };
        if (FAILED(device->CreateQuery(&q, &drawn))) return false;
    }
    if (turn->AcquireSync(0, 100) != S_OK) return false;
    D3D11_BOX all = { 0, 0, 0, w, h, 1 };
    context->CopySubresourceRegion(given.Get(), 0, 0, 0, 0, texture, 0, &all);
    turn->ReleaseSync(0);
    // The plugin plans by how long a picture takes, and that of the graphics card counts too.
    context->End(drawn.Get());
    auto since = Now();
    while (context->GetData(drawn.Get(), nullptr, 0, 0) == S_FALSE && Now() - since < 0.25) SwitchToThread();
    head->card += Now() - since;
    return true;
}

// ---- From OpenGL to Direct3D without leaving the graphics card: WGL_NV_DX_interop, which the drivers of all three makers know ----

static ComPtr<ID3D11Texture2D> across;
static D3D11_TEXTURE2D_DESC acrossIs;
static HANDLE bridge, crossing;
static GLuint acrossName, acrossFrame;
static bool noBridge;

/// What OpenGL drew, with its uppermost line first. False when it has to go through memory.
static bool Cross(unsigned w, unsigned h)
{
    static const auto open = (HANDLE(WINAPI*)(void*))FindGl("wglDXOpenDeviceNV");
    static const auto enter = (HANDLE(WINAPI*)(HANDLE, void*, GLuint, GLenum, GLenum))FindGl("wglDXRegisterObjectNV");
    static const auto leave = (BOOL(WINAPI*)(HANDLE, HANDLE))FindGl("wglDXUnregisterObjectNV");
    static const auto lock = (BOOL(WINAPI*)(HANDLE, GLint, HANDLE*))FindGl("wglDXLockObjectsNV");
    static const auto unlock = (BOOL(WINAPI*)(HANDLE, GLint, HANDLE*))FindGl("wglDXUnlockObjectsNV");
    static const auto blit = (void(APIENTRY*)(GLint, GLint, GLint, GLint, GLint, GLint, GLint, GLint, GLbitfield, GLenum))FindGl("glBlitFramebuffer");
    constexpr GLenum DrawFrameBuffer = 0x8CA9;
    if (noBridge) return false;
    if (!open || !enter || !leave || !lock || !unlock || !blit || !Card() || !bridge && !(bridge = open(device.Get()))) return !(noBridge = true);
    if (!across || acrossIs.Width != w || acrossIs.Height != h)
    {
        if (crossing) leave(bridge, crossing);
        crossing = nullptr;
        if (acrossName) glDeleteTextures(1, &acrossName);
        acrossIs = { w, h, 1, 1, DXGI_FORMAT_R8G8B8A8_UNORM, { 1, 0 }, D3D11_USAGE_DEFAULT, D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET, 0, 0 };
        if (FAILED(device->CreateTexture2D(&acrossIs, nullptr, across.ReleaseAndGetAddressOf()))) return !(noBridge = true);
        glGenTextures(1, &acrossName);
        if (!(crossing = enter(bridge, across.Get(), acrossName, GL_TEXTURE_2D, 2))) { across.Reset(); return !(noBridge = true); }
        if (!acrossFrame) ((MakeSome)FindGl("glGenFramebuffers"))(1, &acrossFrame);
    }
    if (!lock(bridge, 1, &crossing)) return !(noBridge = true);
    auto cut = glIsEnabled(GL_SCISSOR_TEST);
    glDisable(GL_SCISSOR_TEST);
    bindFrame(ReadFrameBuffer, sheet);
    glReadBuffer(0x8CE0);
    bindFrame(DrawFrameBuffer, acrossFrame);
    ((Attach)FindGl("glFramebufferTexture2D"))(DrawFrameBuffer, 0x8CE0, GL_TEXTURE_2D, acrossName, 0);
    auto up = drawing.bottom_left_origin;
    blit(0, 0, w, h, 0, up ? h : 0, w, up ? 0 : h, GL_COLOR_BUFFER_BIT, GL_NEAREST);
    bindFrame(FrameBuffer, 0);
    if (cut) glEnable(GL_SCISSOR_TEST);
    if (!unlock(bridge, 1, &crossing) || !Hand(across.Get(), acrossIs, w, h)) return false;
    head->stays = 1;
    head->place = place;
    return true;
}

static bool FromCard(unsigned& w, unsigned& h);
static bool Read(ID3D11Texture2D* texture, unsigned& w, unsigned& h);

/// Brings the picture that stayed on the graphics card to where the plugin looks.
static bool Bring()
{
    if (!given || !head->stays || turn->AcquireSync(0, 100) != S_OK) return false;
    unsigned w = givenIs.Width, h = givenIs.Height;
    auto good = Read(given.Get(), w, h);
    turn->ReleaseSync(0);
    if (good) { head->width = w; head->height = h; head->stays = 0; head->pictures++; }
    return good;
}

static bool FromCard(unsigned& w, unsigned& h)
{
    if (drawing.context_type == RETRO_HW_CONTEXT_D3D12) return lent && Read(lent.Get(), w, h);
    // The emulator leaves the picture as what a shader would read first.
    ComPtr<ID3D11ShaderResourceView> view;
    context->PSGetShaderResources(0, 1, &view);
    if (!view) return false;
    ComPtr<ID3D11Resource> resource;
    ComPtr<ID3D11Texture2D> texture;
    view->GetResource(&resource);
    if (FAILED(resource.As(&texture))) return false;
    return Read(texture.Get(), w, h);
}

static bool Read(ID3D11Texture2D* texture, unsigned& w, unsigned& h)
{
    D3D11_TEXTURE2D_DESC is;
    texture->GetDesc(&is);
    bool red = Red(is.Format), tens = is.Format == DXGI_FORMAT_R10G10B10A2_UNORM;
    if (!red && !tens && is.Format != DXGI_FORMAT_B8G8R8A8_UNORM && is.Format != DXGI_FORMAT_B8G8R8X8_UNORM) { Tell("A picture of the unknown kind " + std::to_string(is.Format)); return false; }
    if (!reading || readingIs.Width != is.Width || readingIs.Height != is.Height || readingIs.Format != is.Format)
    {
        readingIs = is;
        auto d = is;
        d.MipLevels = d.ArraySize = 1; d.SampleDesc = { 1, 0 };
        d.Usage = D3D11_USAGE_STAGING; d.BindFlags = d.MiscFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        if (FAILED(device->CreateTexture2D(&d, nullptr, reading.ReleaseAndGetAddressOf()))) return false;
    }
    w = std::min(w, is.Width);
    h = std::min(h, is.Height);
    if (head->onCard && texture != given.Get() && Hand(texture, is, w, h)) { head->stays = 1; head->place = place; return true; }
    context->CopySubresourceRegion(reading.Get(), 0, 0, 0, 0, texture, 0, nullptr);
    D3D11_MAPPED_SUBRESOURCE m;
    auto since = Now();
    if (FAILED(context->Map(reading.Get(), 0, D3D11_MAP_READ, 0, &m))) return false;
    head->card += Now() - since;
    if (tens) Tens((const uint8_t*)m.pData, m.RowPitch, w, h); else Lines((const uint8_t*)m.pData, m.RowPitch, w, h, red);
    context->Unmap(reading.Get(), 0);
    return true;
}

static void Video(const void* data, unsigned w, unsigned h, size_t pitch)
{
    if (!data || !w || !h || head->blind || (size_t)w * h * 4 > room) return;
    head->stays = 0;
    if (data == RETRO_HW_FRAME_BUFFER_VALID) { if (gl ? !(head->onCard && Cross(w, h)) && !FromGl(w, h) : !device || !FromCard(w, h)) return; }
    else if (format == 1) Lines((const uint8_t*)data, pitch, w, h, false);
    else
        for (unsigned y = 0; y < h; y++)
        {
            auto from = (const uint16_t*)((const uint8_t*)data + y * pitch);
            auto to = (uint32_t*)data_ + (size_t)y * w;
            for (unsigned x = 0; x < w; x++)
            {
                // The highest bits again as the lowest, so that white is white.
                uint32_t p = from[x], r = format == 2 ? p >> 11 : p >> 10 & 31, g = format == 2 ? p >> 5 & 63 : p >> 5 & 31, b = p & 31;
                to[x] = (r << 3 | r >> 2) << 16 | (format == 2 ? g << 2 | g >> 4 : g << 3 | g >> 2) << 8 | (b << 3 | b >> 2);
            }
        }
    head->width = w; head->height = h; head->pictures++;
}

static size_t Audio(const int16_t* data, size_t frames)
{
    std::lock_guard g(lock_);
    if (heard.size() + frames * channels > SoundRoom) return frames;
    if (channels == 2) heard.insert(heard.end(), data, data + frames * 2);
    else for (size_t i = 0; i < frames; i++) heard.insert(heard.end(), { data[i * 2], data[i * 2 + 1], 0, 0, 0, 0 });
    return frames;
}

static void AudioOne(int16_t left, int16_t right) { int16_t both[] = { left, right }; Audio(both, 1); }
static void Poll() {}

constexpr int Touch = 2; // In the place of the second button: a finger on a screen, not where a remote points.
static int16_t Input(unsigned port, unsigned kind, unsigned index, unsigned id)
{
    if (port >= Players) return 0;
    if (port == 0 && (kind & 0xFF) == RETRO_DEVICE_JOYPAD) { LARGE_INTEGER now; QueryPerformanceCounter(&now); head->read = now.QuadPart; }
    if ((kind & 0xFF) == RETRO_DEVICE_JOYPAD && id == RETRO_DEVICE_ID_JOYPAD_MASK) return (int16_t)(head->held[port] & 0xFFFF); // All at once. The PlayStation 2 asks for Start, Select, L3 and R3 only like this.
    if ((kind & 0xFF) == RETRO_DEVICE_JOYPAD) return id < 16 ? head->held[port] >> id & 1 : 0;
    if ((kind & 0xFF) == RETRO_DEVICE_KEYBOARD) return id < KeyRoom ? head->keys[id / 32] >> id % 32 & 1 : 0;
    if ((kind & 0xFF) == RETRO_DEVICE_MOUSE) return id < 4 && port == 0 ? (int16_t)std::clamp(head->mouse[id], -32767, 32767) : 0;
    if ((kind & 0xFF) == RETRO_DEVICE_POINTER && head->mouse[3] == Touch) return id == RETRO_DEVICE_ID_POINTER_COUNT ? port == 0 && head->mouse[2] : id < 3 && port == 0 && index == 0 ? (int16_t)std::clamp(head->mouse[id], -32767, 32767) : 0;
    if ((kind & 0xFF) == RETRO_DEVICE_POINTER) return index > 0 ? 0 : id < 2 ? (int16_t)(std::clamp(head->points[port][id], -1.0f, 1.0f) * 32767) : id == RETRO_DEVICE_ID_POINTER_PRESSED;
    if ((kind & 0xFF) != RETRO_DEVICE_ANALOG) return 0;
    if (index == RETRO_DEVICE_INDEX_ANALOG_BUTTON && (id == RETRO_DEVICE_ID_JOYPAD_L2 || id == RETRO_DEVICE_ID_JOYPAD_R2))
        if (float much = head->triggers[port][id == RETRO_DEVICE_ID_JOYPAD_R2]; much > 0) return (int16_t)(std::min(much, 1.0f) * 32767);
    if (index == RETRO_DEVICE_INDEX_ANALOG_BUTTON) return id < 16 && (head->held[port] >> id & 1) ? 32767 : 0; // How far a button is pressed.
    return index < 2 && id < 2 ? (int16_t)(std::clamp(head->sticks[port][index * 2 + id], -1.0f, 1.0f) * 32767) : 0;
}

static decltype(&retro_run) run;
static decltype(&retro_serialize_size) stateSize;
static decltype(&retro_serialize) save;
static decltype(&retro_unserialize) restore;
template<class T> static T Find(T, const char* name) { return (T)GetProcAddress(library, name); }
#define FIND(f) Find(&f, #f)

static std::wstring Wide(const std::string& s)
{
    std::wstring w(MultiByteToWideChar(CP_UTF8, 0, s.c_str(), -1, nullptr, 0), 0);
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), -1, w.data(), (int)w.size());
    w.pop_back();
    return w;
}

static void Choose(const char* t)
{
    while (*t)
    {
        std::string key = t; t += key.size() + 1;
        std::string value = t; t += value.size() + 1;
        auto& now = options[key];
        if (now != value) { now = value; optionsNew = true; }
    }
}

static void Seat(bool all)
{
    static int before[Players];
    for (int i = 0; i < 7; i++)
    {
        int now = i < Players ? head->devices[i] : 0;
        if (!all && (i >= Players || now == before[i])) continue;
        if (i < Players) before[i] = now;
        FIND(retro_set_controller_port_device)(i, now);
    }
}

static bool Start()
{
    const char* t = head->text;
    std::string parts[4];
    for (auto& p : parts) { p = t; t += p.size() + 1; }
    Choose(t);
    saves = parts[2]; systems = parts[3];
    plainCard = parts[0].find("pcsx2") != std::string::npos; // It has no shaders for 11.1.
    seats = parts[0].find("rpcs3") != std::string::npos;
    library = LoadLibraryExW(Wide(parts[0]).c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!library) { Tell("The emulator can't be loaded: " + std::to_string(GetLastError())); return false; }
    run = FIND(retro_run); stateSize = FIND(retro_serialize_size); save = FIND(retro_serialize); restore = FIND(retro_unserialize);
    FIND(retro_set_environment)(Environment);
    FIND(retro_init)();
    FIND(retro_set_video_refresh)(Video);
    FIND(retro_set_audio_sample)(AudioOne);
    FIND(retro_set_audio_sample_batch)(Audio);
    FIND(retro_set_input_poll)(Poll);
    FIND(retro_set_input_state)(Input);
    retro_game_info game = { parts[1].c_str(), nullptr, 0, nullptr }; // All that run here open the file themselves.
    if (!FIND(retro_load_game)(&game)) return false;
    if (seats) Seat(true);
    else for (int i = 0; i < Players - 1; i++) FIND(retro_set_controller_port_device)(i, head->devices[i]);
    retro_system_av_info info = {};
    FIND(retro_get_system_av_info)(&info);
    if (gl) MakeSheet(info.geometry.max_width, info.geometry.max_height);
    if (draws && drawing.context_reset) drawing.context_reset();
    Measure(info);
    return true;
}

static bool Do(int order)
{
    switch (order)
    {
        case Load: return Start();
        case Run: if (seats) Seat(false); run(); return true;
        case Save:
        {
            auto size = stateSize();
            head->stateSize = size;
            return size && size <= room && save(data_, size);
        }
        case Restore: return head->stateSize <= room && restore(data_, head->stateSize);
        case Reset: FIND(retro_reset)(); return true;
        case Options: Choose(head->text); return true;
        case Fetch: return Bring();
        case Disc:
            if (!changer.replace_image_index && !changer.set_image_index) return false;
            // The lid is opened, another one taken, and the lid closed.
            changer.set_eject_state(true);
            changer.set_image_index(head->argument);
            changer.set_eject_state(false);
            return true;
        case Close:
            FIND(retro_unload_game)();
            FIND(retro_deinit)();
            return true;
    }
    return false;
}

/// Says where it happened, for the log of the plugin, and ends at once.
static LONG WINAPI Crash(EXCEPTION_POINTERS* e)
{
    HMODULE in = nullptr;
    char name[MAX_PATH] = "machine code of the game";
    auto at = e->ExceptionRecord->ExceptionAddress;
    if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)at, &in)) GetModuleFileNameA(in, name, MAX_PATH);
    auto last = strrchr(name, '\\');
    snprintf(head->log, LogRoom, "The emulator crashed: %08lX at %s+%llX", e->ExceptionRecord->ExceptionCode, last ? last + 1 : name, (unsigned long long)((char*)at - (char*)in));
    TerminateProcess(GetCurrentProcess(), 3);
    return EXCEPTION_EXECUTE_HANDLER;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR line, int)
{
    wchar_t name[128];
    DWORD parent;
    if (swscanf_s(line, L"%127s %lu", name, (unsigned)128, &parent) != 2) return 1;
    std::wstring n = name;
    auto memory = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, name);
    HANDLE wait[] = { OpenEventW(SYNCHRONIZE, FALSE, (n + L"go").c_str()), OpenProcess(SYNCHRONIZE, FALSE, parent) };
    auto done = OpenEventW(EVENT_MODIFY_STATE, FALSE, (n + L"done").c_str());
    if (!memory || !wait[0] || !wait[1] || !done) return 1;
    head = (Head*)MapViewOfFile(memory, FILE_MAP_ALL_ACCESS, 0, 0, 0);
    if (!head) return 1;
    MEMORY_BASIC_INFORMATION is;
    VirtualQuery(head, &is, sizeof is);
    data_ = (uint8_t*)head + DataAt;
    room = is.RegionSize - DataAt;

    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);
    SetUnhandledExceptionFilter(Crash);
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    // Windows saves power on programs without a window, which a game would feel.
    PROCESS_POWER_THROTTLING_STATE power = { PROCESS_POWER_THROTTLING_CURRENT_VERSION, PROCESS_POWER_THROTTLING_EXECUTION_SPEED | PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION, 0 };
    SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, &power, sizeof power);
    SetPriorityClass(GetCurrentProcess(), ABOVE_NORMAL_PRIORITY_CLASS);
    // The same for the graphics card. Somebody waits for each picture here, while the filter that comes after it can take the rest of the time.
    if (auto first = (LONG (WINAPI*)(HANDLE, int))GetProcAddress(GetModuleHandleW(L"gdi32"), "D3DKMTSetProcessSchedulingPriorityClass")) first(GetCurrentProcess(), 4);
    DWORD task = 0;
    AvSetMmThreadCharacteristicsW(L"Games", &task);

    // Without the plugin there is nothing to do here.
    while (WaitForMultipleObjects(2, wait, FALSE, INFINITE) == WAIT_OBJECT_0)
    {
        auto order = head->order;
        head->card = 0;
        head->good = Do(order);
        if (order != Close && order != Load) { head->discs = changer.get_num_images ? changer.get_num_images() : 0; head->disc = changer.get_image_index ? changer.get_image_index() : 0; }
        {
            std::lock_guard g(lock_);
            head->sounds = (int)(heard.size() / channels);
            head->channels = (int32_t)channels;
            memcpy(head->sound, heard.data(), heard.size() * 2);
            heard.clear();
            memcpy(head->log, said.c_str(), said.size() + 1);
            said.clear();
        }
        SetEvent(done);
        if (order == Close || (order == Load && !head->good)) break;
    }
    // Whatever threads are left end with it.
    TerminateProcess(GetCurrentProcess(), 0);
}
