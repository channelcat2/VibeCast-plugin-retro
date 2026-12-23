// SPDX-License-Identifier: GPL-2.0-or-later
// Mini vMac as a library with the interface of libretro: its disks, pictures, sound, keys and moments.
//
// The files of the disks are only read. What the Mac writes on them is kept beside, in "disks.mac" in the folder with the saves, and belongs to a
// moment as well: a moment with the memory of one time and the disk of another would ruin the disk.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <ctime>
#include <map>
#include <memory>
#include <string>
#include <unordered_map>
#include <vector>
#include <libretro.h>
#include "mac.h"
#include "starter.h"

#ifndef MODEL
#error "MODEL is plus or ii"
#endif
#define TEXT_OF(x) #x
#define TEXT_OF2(x) TEXT_OF(x)

static retro_environment_t environment;
static retro_video_refresh_t video;
static retro_audio_sample_batch_t audio;
static retro_input_poll_t poll;
static retro_input_state_t input;
static retro_log_printf_t say;
static std::string saves;

static std::wstring Wide(const std::string& s)
{
    std::wstring w(MultiByteToWideChar(CP_UTF8, 0, s.c_str(), -1, nullptr, 0), 0);
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), -1, w.data(), (int)w.size());
    w.pop_back();
    return w;
}
struct Closer { void operator()(FILE* f) const { fclose(f); } };
using File = std::unique_ptr<FILE, Closer>;
static File Open(const std::string& path, const wchar_t* how) { return File(_wfopen(Wide(path).c_str(), how)); }
static std::string Option(const char* name)
{
    retro_variable v = { name, nullptr };
    return environment(RETRO_ENVIRONMENT_GET_VARIABLE, &v) && v.value ? v.value : "";
}
static void Complain(const std::string& what) { if (say) say(RETRO_LOG_ERROR, "%s", what.c_str()); }

// ---- Disks ----

using Block = std::array<uint8_t, 512>;
using Blocks = std::unordered_map<uint32_t, Block>;
struct Disk
{
    std::string name; // Of its file, without the folder.
    File file;
    int64_t from = 0; // Where the volume begins in the file.
    int before = 0; // In a copy of a CD as it is read, with 2352 bytes for each 2048, so many come before them. 0 for all others.
    uint32_t size = 0;
    Blocks changed;
    Blocks ours; // What only we put there, for this time. It is never written down.
    int drive = -1;
    int back = 0; // In so many turns it is put in again.
};
static std::vector<Disk> disks;
struct Kept { std::string name; uint32_t size; Blocks changed; };
static std::vector<Kept> others; // Of disks that are not there today.
static bool written;
static int quiet; // Turns since the last writing.

static uint32_t Big(const uint8_t* p) { return (uint32_t)p[0] << 24 | p[1] << 16 | p[2] << 8 | p[3]; }

static bool Read(Disk& d, uint32_t at, void* to, size_t count)
{
    if (d.before == 0) return _fseeki64(d.file.get(), d.from + at, SEEK_SET) == 0 && fread(to, 1, count, d.file.get()) == count;
    for (int64_t here = d.from + at; count > 0;)
    {
        size_t in = (size_t)(here % 2048), n = std::min<size_t>(2048 - in, count);
        if (_fseeki64(d.file.get(), here / 2048 * 2352 + d.before + in, SEEK_SET) != 0 || fread(to, 1, n, d.file.get()) != n) return false;
        to = (uint8_t*)to + n; here += n; count -= n;
    }
    return true;
}

/// Finds the volume in a file. Copies of floppies made with Disk Copy have a head, and hard disks and CDs a list of what is where on them.
static bool Look(Disk& d)
{
    if (_fseeki64(d.file.get(), 0, SEEK_END) != 0) return false;
    int64_t length = _ftelli64(d.file.get());
    uint8_t head[512];
    if (length < 1024 || !Read(d, 0, head, sizeof head)) return false;
    static const uint8_t sync[12] = { 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0 };
    if (memcmp(head, sync, sizeof sync) == 0 && (head[15] == 1 || head[15] == 2))
    {
        d.before = head[15] == 1 ? 16 : 24;
        length = length / 2352 * 2048;
        if (!Read(d, 0, head, sizeof head)) return false;
    }
    if (head[0x52] == 1 && head[0x53] == 0 && head[0] < 64 && Big(head + 0x40) % 512 == 0 && Big(head + 0x40) >= 2048 && 84 + (int64_t)Big(head + 0x40) + Big(head + 0x44) <= length)
    {
        d.from = 84;
        length = Big(head + 0x40);
    }
    else
    {
        uint8_t part[512];
        uint32_t count = 1;
        for (uint32_t i = 1; i <= count && i < 64 && (int64_t)(i + 1) * 512 <= length && Read(d, i * 512, part, sizeof part) && part[0] == 'P' && part[1] == 'M'; i++)
        {
            count = Big(part + 4);
            if (strncmp((const char*)part + 48, "Apple_HFS", 32) != 0) continue;
            int64_t from = (int64_t)Big(part + 8) * 512, size = (int64_t)Big(part + 12) * 512;
            if (from >= length) return false;
            d.from = from;
            length = std::min(size, length - from);
            break;
        }
    }
    d.size = (uint32_t)std::min<int64_t>(length, 0x7FFFFE00) & ~511u;
    return d.size > 0;
}

extern "C" int DiskMove(int drive, int write, uint8_t* data, uint32_t at, uint32_t count)
{
    auto d = std::find_if(disks.begin(), disks.end(), [&](auto& x) { return x.drive == drive; });
    if (d == disks.end() || at > d->size || count > d->size - at) return 0;
    if (!write && d->changed.empty() && d->ours.empty()) return Read(*d, at, data, count);
    while (count > 0)
    {
        uint32_t number = at / 512, in = at % 512, n = std::min(512 - in, count);
        auto now = d->changed.find(number);
        if (write)
        {
            if (now == d->changed.end())
            {
                Block b;
                if (n < 512 && !Read(*d, number * 512, b.data(), 512)) return 0;
                now = d->changed.emplace(number, b).first;
            }
            d->ours.erase(number);
            memcpy(now->second.data() + in, data, n);
            written = true;
            quiet = 0;
        }
        else if (auto own = d->ours.find(number); own != d->ours.end()) memcpy(data, own->second.data() + in, n);
        else if (now != d->changed.end()) memcpy(data, now->second.data() + in, n);
        else if (!Read(*d, at, data, n)) return 0;
        data += n; at += n; count -= n;
    }
    return 1;
}
extern "C" uint32_t DiskSize(int drive) { for (auto& d : disks) if (d.drive == drive) return d.size; return 0; }
/// Here is nobody who could put a disk in again, so it comes back by itself. A Mac that starts anew finds its system that way too.
extern "C" void DiskOut(int drive) { for (auto& d : disks) if (d.drive == drive) { d.drive = -1; d.back = 120; } }

static void Insert(Disk& d) { d.back = 0; d.drive = MacInsert(); if (d.drive < 0) d.back = 120; }

// One after the other: how long the name is, the name, the size, how many blocks, and each with its number.
template<class T> static void Put(std::vector<uint8_t>& to, const T& v) { auto p = (const uint8_t*)&v; to.insert(to.end(), p, p + sizeof v); }
static void Put(std::vector<uint8_t>& to, const std::string& name, uint32_t size, const Blocks& changed)
{
    Put(to, (uint32_t)name.size());
    to.insert(to.end(), name.begin(), name.end());
    Put(to, size);
    Put(to, (uint32_t)changed.size());
    for (auto& [number, b] : changed) { Put(to, number); Put(to, b); }
}
struct Reader
{
    const uint8_t* at; size_t left; bool fine = true;
    template<class T> T Take() { T v{}; if (left < sizeof v) fine = false; else { memcpy(&v, at, sizeof v); at += sizeof v; left -= sizeof v; } return v; }
    bool Disk(Kept& k)
    {
        auto length = Take<uint32_t>();
        if (!fine || length > left || length > 4096) return fine = false;
        k.name.assign((const char*)at, length); at += length; left -= length;
        k.size = Take<uint32_t>();
        auto count = Take<uint32_t>();
        if (!fine || (uint64_t)count * 516 > left) return fine = false;
        for (uint32_t i = 0; i < count; i++) { auto number = Take<uint32_t>(); auto b = Take<Block>(); if (number >= k.size / 512) return fine = false; k.changed.emplace(number, b); }
        return true;
    }
};

static std::string Written() { return saves + "\\disks.mac"; }
constexpr uint32_t Mark = 0x3144434D; // MCD1

static void Remember()
{
    if (!written) return;
    std::vector<uint8_t> all;
    Put(all, Mark);
    Put(all, (uint32_t)(disks.size() + others.size()));
    for (auto& d : disks) Put(all, d.name, d.size, d.changed);
    for (auto& k : others) Put(all, k.name, k.size, k.changed);
    auto to = Written(), fresh = to + ".new";
    {
        auto f = Open(fresh, L"wb");
        if (!f || fwrite(all.data(), 1, all.size(), f.get()) != all.size() || fflush(f.get()) != 0) { Complain("The disks can't be written down"); quiet = -600; return; }
    }
    // The old file is there until the new one is whole.
    if (MoveFileExW(Wide(fresh).c_str(), Wide(to).c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) written = false;
    else { Complain("The disks can't be written down: " + std::to_string(GetLastError())); quiet = -600; }
}

static void Recall()
{
    auto f = Open(Written(), L"rb");
    if (!f) return;
    std::vector<uint8_t> all;
    _fseeki64(f.get(), 0, SEEK_END);
    all.resize((size_t)_ftelli64(f.get()));
    _fseeki64(f.get(), 0, SEEK_SET);
    all.resize(fread(all.data(), 1, all.size(), f.get()));
    f.reset();
    Reader r{ all.data(), all.size() };
    std::vector<Kept> found;
    if (r.Take<uint32_t>() == Mark) for (auto n = r.Take<uint32_t>(); r.fine && n > 0; n--) { Kept k; if (r.Disk(k)) found.push_back(std::move(k)); }
    else r.fine = false;
    if (!r.fine)
    {
        // Kept for whoever might get something out of it, instead of being written over.
        MoveFileExW(Wide(Written()).c_str(), Wide(Written() + ".damaged").c_str(), MOVEFILE_REPLACE_EXISTING);
        Complain("What was written on the disks can't be read, so they are as they came");
        return;
    }
    for (auto& k : found)
    {
        auto d = std::find_if(disks.begin(), disks.end(), [&](auto& x) { return x.name == k.name && x.size == k.size && x.changed.empty(); });
        if (d != disks.end()) d->changed = std::move(k.changed); else others.push_back(std::move(k));
    }
}

// ---- Straight into the game ----
//
// In place of the Finder the Mac starts a small program of ours (tools/mac_starter.py), which opens the game and says when it was left. The file of the
// disk stays as it is: the Mac only reads other bytes where the Finder is.

static bool Part(Disk& d, uint32_t at, uint8_t* to)
{
    if (at / 512 >= d.size / 512) return false;
    if (auto now = d.changed.find(at / 512); now != d.changed.end()) { memcpy(to, now->second.data(), 512); return true; }
    return Read(d, at, to, 512);
}
static uint16_t Short(const uint8_t* p) { return (uint16_t)(p[0] << 8 | p[1]); }

static std::vector<uint8_t> Bytes(const std::string& hex)
{
    std::vector<uint8_t> all;
    for (size_t i = 0; i + 1 < hex.size(); i += 2) all.push_back((uint8_t)strtoul(hex.substr(i, 2).c_str(), nullptr, 16));
    return all;
}

/// What the first sector of a volume says, and where the pieces of its files are.
struct Volume
{
    Disk& d;
    bool first; // As the disk came, without what was written since.
    uint8_t about[512];
    uint32_t unit = 0, begin = 0;
    Volume(Disk& d, bool first) : d(d), first(first)
    {
        if (!Sector(1024, about) || about[0] != 'B' || about[1] != 'D' || Big(about + 20) % 512 != 0) return;
        unit = Big(about + 20);
        begin = Short(about + 28) * 512u;
    }
    bool Sector(uint32_t at, uint8_t* to) { return first ? at / 512 < d.size / 512 && Read(d, at, to, 512) : Part(d, at, to); }
    /// Where a piece of a file is that begins in up to three stretches. The Finder and the list of files are hardly ever in more.
    int64_t Place(const uint8_t* stretches, uint32_t off)
    {
        for (int i = 0; i < 3; i++)
        {
            uint32_t size = Short(stretches + i * 4 + 2) * unit;
            if (off < size) return (int64_t)begin + (int64_t)Short(stretches + i * 4) * unit + off;
            off -= size;
        }
        return -1;
    }
    /// Goes through all files until one is the right one. Each has the folder and the name first, and then what is known of it.
    template<class F> bool Find(F right)
    {
        uint8_t node[512];
        auto list = [&](uint32_t number) { auto at = number > 0xFFFFFF ? -1 : Place(about + 150, number * 512); return at >= 0 && at < d.size && Sector((uint32_t)at, node); };
        if (unit == 0 || !list(0)) return false;
        uint32_t next = Big(node + 24);
        for (int tries = 0; next != 0 && tries < 100000; tries++)
        {
            if (!list(next) || node[8] != 0xFF) return false;
            next = Big(node);
            for (int i = 0, count = std::min<int>(Short(node + 10), 200); i < count; i++)
            {
                unsigned r = Short(node + 510 - i * 2);
                if (r + 8 > 512 || node[r] < 6) continue;
                unsigned f = r + ((node[r] + 2u) & ~1u);
                if (f + 102 > 512 || node[f] != 2 || node[r + 6] > 31 || r + 7 + node[r + 6] > 512) continue;
                if (right(Big(node + r + 2), std::string((const char*)node + r + 7, node[r + 6]), node + f)) return true;
            }
        }
        return false;
    }
};

/// Somebody may have given the program, or its disk, another name in the Finder, or put it in another folder: a click and a key are enough. It
/// keeps its number, so it is found again by that.
static std::vector<uint8_t> Followed(std::vector<uint8_t> wishes)
{
    std::string disk((const char*)wishes.data() + 7, std::min<size_t>(wishes[6], 27)), name((const char*)wishes.data() + 41, wishes[40]);
    uint32_t made = Big(wishes.data() + 2), folder = Big(wishes.data() + 36);
    for (auto& d : disks)
    {
        if (d.changed.empty()) continue;
        Volume was(d, true), now(d, false);
        if (was.unit == 0 || now.unit == 0 || Big(was.about + 2) != made || was.about[36] != disk.size() || memcmp(was.about + 37, disk.data(), disk.size()) != 0) continue;
        uint32_t number = 0;
        if (!was.Find([&](uint32_t in, const std::string& called, const uint8_t* file) { if (in != folder || called != name) return false; number = Big(file + 20); return true; })) continue;
        now.Find([&](uint32_t in, const std::string& called, const uint8_t* file)
        {
            if (Big(file + 20) != number) return false;
            memcpy(wishes.data() + 2, now.about + 2, 4);
            memset(wishes.data() + 6, 0, 30);
            wishes[6] = std::min<uint8_t>(now.about[36], 27);
            memcpy(wishes.data() + 7, now.about + 37, wishes[6]);
            for (int i = 0; i < 4; i++) wishes[36 + i] = (uint8_t)(in >> (24 - i * 8));
            wishes.resize(41);
            wishes[40] = (uint8_t)called.size();
            wishes.insert(wishes.end(), called.begin(), called.end());
            return true;
        });
        break;
    }
    return wishes;
}

/// Puts our program over the Finder of a disk. What it is to open comes as bytes, in the way that program wants them.
static bool Start(Disk& d, const std::vector<uint8_t>& wishes)
{
    Volume v(d, false);
    uint32_t folder = v.unit == 0 ? 0 : Big(v.about + 92);
    uint8_t where[12];
    if (sizeof Starter < Wishes + wishes.size() || folder == 0) return false;
    if (!v.Find([&](uint32_t in, const std::string&, const uint8_t* file)
    {
        if (in != folder || memcmp(file + 4, "FNDR", 4) != 0) return false;
        memcpy(where, file + 86, 12);
        return Big(file + 36) >= sizeof Starter;
    })) return false;
    std::vector<uint8_t> all((sizeof Starter + 511) & ~511u);
    memcpy(all.data(), Starter, sizeof Starter);
    memcpy(all.data() + Wishes, wishes.data(), wishes.size());
    Blocks ours;
    for (uint32_t off = 0; off < all.size(); off += 512)
    {
        auto at = v.Place(where, off);
        if (at < 0 || at + 512 > d.size) return false;
        Block b;
        memcpy(b.data(), all.data() + off, 512);
        ours[(uint32_t)(at / 512)] = b;
    }
    d.ours = std::move(ours);
    return true;
}

// ---- The Mac ----

extern "C" IMAGE_DOS_HEADER __ImageBase;


/// Where in memory all is that the Mac knows. The places are the same each time, since what it knows has places in it.
static uint8_t* block;
static unsigned blockSize;
static uint8_t* Section(uint32_t& size)
{
    auto base = (uint8_t*)&__ImageBase;
    auto nt = (IMAGE_NT_HEADERS*)(base + __ImageBase.e_lfanew);
    auto s = IMAGE_FIRST_SECTION(nt);
    for (int i = 0; i < nt->FileHeader.NumberOfSections; i++) if (strncmp((const char*)s[i].Name, "macs", 8) == 0) { size = s[i].Misc.VirtualSize; return base + s[i].VirtualAddress; }
    size = 0;
    return nullptr;
}

/// Seconds since 1904, as the clock on the wall has it.
static uint32_t Date()
{
    auto now = time(nullptr);
    tm here;
    localtime_s(&here, &now);
    return (uint32_t)(_mkgmtime(&here) + 2082844800LL);
}

static unsigned width, height;
static std::vector<uint32_t> picture;
static float before, after;

/// How far our program is, or 0 when it doesn't run.
static int Step()
{
    static uint32_t where;
    auto m = MacMemory();
    // Before System 7 only one program runs, and what they leave each other is in one place. Later each has its own.
    if (Short(m + 0x15A) < 0x700) return memcmp(m + 0xA78, "VBCT", 4) == 0 ? Short(m + 0xA7C) : 0;
    auto there = [&](uint32_t at) { return memcmp(m + at, "VbCaVbCa", 8) == 0; };
    if (where == 0 || !there(where))
    {
        static int turn;
        where = 0;
        if (++turn % 10 != 0) return 0; // It takes a while to look through all of it.
        for (uint32_t at = 0x1000; at + 12 <= MacMemorySize(); at += 2) if (m[at] == 'V' && there(at)) { where = at; break; }
        if (where == 0) return 0;
    }
    return Short(m + where + 8);
}
enum { Begun = 1, Opened, Left, Kept_, Failed };
static void Choose();
static bool unseen; // The Mac is still to start, which nobody has to watch.
static std::string title; // Of the program that is opened.
static std::vector<uint8_t> wishes; // Which program that is, for ours. Empty when the Mac shows its desktop.
static std::vector<uint8_t> asleep; // All that the Mac knows before it does anything.

/// Turns the Mac off and on. The Macintosh II doesn't get through the reset of Mini vMac: it stands still for ever.
/// @param direct Whether the game is opened right away.
static void Fresh(bool direct)
{
    uint32_t n;
    auto section = Section(n);
    memcpy(section, asleep.data(), n);
    memcpy(block, asleep.data() + n, blockSize);
    Choose();
    disks[0].ours.clear();
    unseen = false;
    if (direct && !wishes.empty())
    {
        auto today = Followed(wishes);
        title.assign((const char*)today.data() + 41, today[40]);
        unseen = Start(disks[0], today);
    }
    for (auto& d : disks) Insert(d);
}

static void Silent()
{
    unsigned count;
    for (auto& d : disks) if (d.drive < 0 && d.back > 0 && --d.back == 0) Insert(d);
    MacTick(Date());
    MacSound(&count);
}

/// Runs the Mac as fast as it goes until the game shows something.
static bool Ready()
{
    unseen = false;
    auto since = GetTickCount64();
    int turns = 0, open = 0;
    while (turns++ < 60 * 150 && GetTickCount64() - since < 12000 && open < 60 * 15 && !MacOff())
    {
        Silent();
        int step = Step();
        if (step > Opened) break;
        if (step != Opened) continue;
        open++;
        auto m = MacMemory();
        if (Big(m + 0x9D6) != 0 && m[0x910] == title.size() && memcmp(m + 0x911, title.data(), title.size()) == 0) break;
    }
    int step = Step();
    if (say) say(RETRO_LOG_INFO, "the Mac was ready after %d turns in %d ms, step %d", turns, (int)(GetTickCount64() - since), step);
    return step == Begun || step == Opened;
}
static void Hurry()
{
    if (Ready()) return;
    // It is started in the usual way then, with its desktop. Reset tries it again.
    Complain("The game can't be opened directly");
    Fresh(false);
}

static bool crossPoints;
static void Choose() { MacSpeed(std::clamp(atoi(Option("mac_speed").c_str()), 0, 4)); crossPoints = Option("mac_cross") == "pointer"; }

struct Key { uint16_t from; uint8_t to; };
static const Key keys[] = {
    { RETROK_a, 0x00 }, { RETROK_b, 0x0B }, { RETROK_c, 0x08 }, { RETROK_d, 0x02 }, { RETROK_e, 0x0E }, { RETROK_f, 0x03 }, { RETROK_g, 0x05 }, { RETROK_h, 0x04 }, { RETROK_i, 0x22 },
    { RETROK_j, 0x26 }, { RETROK_k, 0x28 }, { RETROK_l, 0x25 }, { RETROK_m, 0x2E }, { RETROK_n, 0x2D }, { RETROK_o, 0x1F }, { RETROK_p, 0x23 }, { RETROK_q, 0x0C }, { RETROK_r, 0x0F },
    { RETROK_s, 0x01 }, { RETROK_t, 0x11 }, { RETROK_u, 0x20 }, { RETROK_v, 0x09 }, { RETROK_w, 0x0D }, { RETROK_x, 0x07 }, { RETROK_y, 0x10 }, { RETROK_z, 0x06 },
    { RETROK_1, 0x12 }, { RETROK_2, 0x13 }, { RETROK_3, 0x14 }, { RETROK_4, 0x15 }, { RETROK_5, 0x17 }, { RETROK_6, 0x16 }, { RETROK_7, 0x1A }, { RETROK_8, 0x1C }, { RETROK_9, 0x19 }, { RETROK_0, 0x1D },
    { RETROK_SPACE, 0x31 }, { RETROK_RETURN, 0x24 }, { RETROK_BACKSPACE, 0x33 }, { RETROK_TAB, 0x30 }, { RETROK_ESCAPE, 0x35 }, { RETROK_DELETE, 0x75 }, { RETROK_INSERT, 0x72 },
    { RETROK_HOME, 0x73 }, { RETROK_END, 0x77 }, { RETROK_PAGEUP, 0x74 }, { RETROK_PAGEDOWN, 0x79 }, { RETROK_LEFT, 0x7B }, { RETROK_RIGHT, 0x7C }, { RETROK_DOWN, 0x7D }, { RETROK_UP, 0x7E },
    { RETROK_MINUS, 0x1B }, { RETROK_EQUALS, 0x18 }, { RETROK_BACKSLASH, 0x2A }, { RETROK_OEM_102, 0x32 }, { RETROK_COMMA, 0x2B }, { RETROK_PERIOD, 0x2F }, { RETROK_SLASH, 0x2C }, { RETROK_SEMICOLON, 0x29 },
    { RETROK_QUOTE, 0x27 }, { RETROK_LEFTBRACKET, 0x21 }, { RETROK_RIGHTBRACKET, 0x1E }, { RETROK_BACKQUOTE, 0x32 },
    { RETROK_KP0, 0x52 }, { RETROK_KP1, 0x53 }, { RETROK_KP2, 0x54 }, { RETROK_KP3, 0x55 }, { RETROK_KP4, 0x56 }, { RETROK_KP5, 0x57 }, { RETROK_KP6, 0x58 }, { RETROK_KP7, 0x59 }, { RETROK_KP8, 0x5B }, { RETROK_KP9, 0x5C },
    { RETROK_KP_PERIOD, 0x41 }, { RETROK_KP_DIVIDE, 0x4B }, { RETROK_KP_MULTIPLY, 0x43 }, { RETROK_KP_MINUS, 0x4E }, { RETROK_KP_PLUS, 0x45 }, { RETROK_KP_ENTER, 0x4C }, { RETROK_KP_EQUALS, 0x51 }, { RETROK_NUMLOCK, 0x47 },
    { RETROK_LSHIFT, 0x38 }, { RETROK_RSHIFT, 0x38 }, { RETROK_CAPSLOCK, 0x39 },
    // Where a PC has Ctrl for its commands, a Mac has the key with the clover leaf.
    { RETROK_LCTRL, 0x37 }, { RETROK_LSUPER, 0x37 }, { RETROK_RSUPER, 0x37 }, { RETROK_LALT, 0x3A }, { RETROK_RALT, 0x3A }, { RETROK_RCTRL, 0x3B },
    { RETROK_F1, 0x7A }, { RETROK_F2, 0x78 }, { RETROK_F3, 0x63 }, { RETROK_F4, 0x76 }, { RETROK_F5, 0x60 }, { RETROK_F6, 0x61 }, { RETROK_F7, 0x62 }, { RETROK_F8, 0x64 }, { RETROK_F9, 0x65 }, { RETROK_F10, 0x6D }, { RETROK_F11, 0x67 }, { RETROK_F12, 0x6F },
};

// What a controller presses. The bottom button and the right trigger are the one of the mouse, and the stick moves it.
struct Press { uint8_t button, to; };
static const Press presses[] = {
    { RETRO_DEVICE_ID_JOYPAD_A, 0x31 }, { RETRO_DEVICE_ID_JOYPAD_X, 0x30 }, { RETRO_DEVICE_ID_JOYPAD_L, 0x38 }, { RETRO_DEVICE_ID_JOYPAD_R, 0x3A }, { RETRO_DEVICE_ID_JOYPAD_L2, 0x37 },
    { RETRO_DEVICE_ID_JOYPAD_START, 0x24 }, { RETRO_DEVICE_ID_JOYPAD_SELECT, 0x35 },
};
static const Press cross[] = { { RETRO_DEVICE_ID_JOYPAD_UP, 0x7E }, { RETRO_DEVICE_ID_JOYPAD_DOWN, 0x7D }, { RETRO_DEVICE_ID_JOYPAD_LEFT, 0x7B }, { RETRO_DEVICE_ID_JOYPAD_RIGHT, 0x7C } };
// Numbers no key has: a remote control moves the mouse with them. Up, down, left, right, the button, and to keep it down until the next time.
constexpr unsigned Remote = 500;

static bool keeps, keepWas; // The button of the mouse stays down, as menus of a Mac want it.
static int steady; // For how many turns the pointer has been sent in steps.
static float leftX, leftY; // Less than a point.
static bool Pad(unsigned b) { return input(0, RETRO_DEVICE_JOYPAD, 0, b) != 0; }

/// Where the mouse goes and whether its button is down, from everything there is.
static void Point()
{
    float size = width / 512.0f, x = 0, y = 0;
    for (unsigned stick : { RETRO_DEVICE_INDEX_ANALOG_LEFT, RETRO_DEVICE_INDEX_ANALOG_RIGHT })
    {
        float h = input(0, RETRO_DEVICE_ANALOG, stick, RETRO_DEVICE_ID_ANALOG_X) / 32767.0f, v = input(0, RETRO_DEVICE_ANALOG, stick, RETRO_DEVICE_ID_ANALOG_Y) / 32767.0f;
        float out = std::min(1.0f, sqrtf(h * h + v * v));
        if (out < 0.12f) continue;
        // Slow near the middle, to hit small things.
        float fast = (out - 0.12f) / 0.88f;
        fast = (0.4f + 7.6f * fast * fast) * size * (stick == RETRO_DEVICE_INDEX_ANALOG_LEFT ? 1.0f : 0.4f);
        x += h / out * fast; y += v / out * fast;
    }
    int h = 0, v = 0;
    for (int i = 0; i < 4; i++) if (input(0, RETRO_DEVICE_KEYBOARD, 0, Remote + i) || (crossPoints && Pad(cross[i].button))) (i < 2 ? v : h) += i % 2 ? 1 : -1;
    if (h || v)
    {
        float fast = std::min(1.0f + steady++ * 0.12f, 9.0f) * size;
        x += h * fast; y += v * fast;
    }
    else steady = 0;
    leftX += x; leftY += y;
    int goX = (int)leftX, goY = (int)leftY;
    leftX -= goX; leftY -= goY;

    bool click = input(0, RETRO_DEVICE_MOUSE, 0, RETRO_DEVICE_ID_MOUSE_LEFT) || input(0, RETRO_DEVICE_KEYBOARD, 0, Remote + 4) || Pad(RETRO_DEVICE_ID_JOYPAD_B) || Pad(RETRO_DEVICE_ID_JOYPAD_R2);
    bool keep = input(0, RETRO_DEVICE_KEYBOARD, 0, Remote + 5) || Pad(RETRO_DEVICE_ID_JOYPAD_Y);
    if (keep && !keepWas) keeps = !keeps;
    else if (click) keeps = false;
    keepWas = keep;
    MacMouse(input(0, RETRO_DEVICE_MOUSE, 0, RETRO_DEVICE_ID_MOUSE_X) + goX, input(0, RETRO_DEVICE_MOUSE, 0, RETRO_DEVICE_ID_MOUSE_Y) + goY, click || keeps);
}

RETRO_API void retro_set_environment(retro_environment_t e) { environment = e; }
RETRO_API void retro_set_video_refresh(retro_video_refresh_t v) { video = v; }
RETRO_API void retro_set_audio_sample(retro_audio_sample_t) {}
RETRO_API void retro_set_audio_sample_batch(retro_audio_sample_batch_t a) { audio = a; }
RETRO_API void retro_set_input_poll(retro_input_poll_t p) { poll = p; }
RETRO_API void retro_set_input_state(retro_input_state_t i) { input = i; }
RETRO_API unsigned retro_api_version() { return RETRO_API_VERSION; }
RETRO_API void retro_get_system_info(retro_system_info* i) { *i = { "Mini vMac " TEXT_OF2(MODEL), "36.04", "dsk|img|image|hfv|hda|m3u", true, true }; }
RETRO_API void retro_set_controller_port_device(unsigned, unsigned) {}
RETRO_API void retro_init()
{
    retro_log_callback l{};
    if (environment(RETRO_ENVIRONMENT_GET_LOG_INTERFACE, &l)) say = l.log;
}
RETRO_API void retro_deinit() {}

RETRO_API void retro_get_system_av_info(retro_system_av_info* i)
{
    MacSize(&width, &height);
    // 370 pieces of sound belong to a picture. The points of both were square.
    i->timing = { 60.14742, 60.14742 * 370 };
    i->geometry = { width, height, width, height, (float)width / height };
}

static std::vector<std::string> Listed(const std::string& path)
{
    if (path.size() < 4 || _stricmp(path.c_str() + path.size() - 4, ".m3u") != 0) return { path };
    std::vector<std::string> all;
    auto f = Open(path, L"rb");
    char line[8192];
    while (f && fgets(line, sizeof line, f.get()))
    {
        std::string s = line;
        while (!s.empty() && (s.back() == '\n' || s.back() == '\r')) s.pop_back();
        if (s.starts_with("\xEF\xBB\xBF")) s.erase(0, 3);
        if (!s.empty()) all.push_back(s);
    }
    return all;
}

RETRO_API bool retro_load_game(const retro_game_info* game)
{
    if (!game || !game->path) return false;
    int format = RETRO_PIXEL_FORMAT_XRGB8888;
    if (!environment(RETRO_ENVIRONMENT_SET_PIXEL_FORMAT, &format)) return false;
    const char* folder = nullptr;
    saves = environment(RETRO_ENVIRONMENT_GET_SAVE_DIRECTORY, &folder) && folder ? folder : ".";

    std::vector<uint8_t> rom(MacRom());
    auto from = Option("mac_rom");
    if (auto f = Open(from, L"rb"); !f || fread(rom.data(), 1, rom.size(), f.get()) != rom.size() || fgetc(f.get()) != EOF) { Complain("The ROM of the Mac can't be read, or is of another one: " + from); return false; }

    auto paths = Listed(game->path);
    // The Mac starts from the first disk that has a system.
    if (auto system = Option("mac_system"); !system.empty()) paths.insert(paths.begin(), system);
    for (auto& p : paths)
    {
        Disk d;
        auto slash = p.find_last_of("\\/");
        d.name = slash == std::string::npos ? p : p.substr(slash + 1);
        d.file = Open(p, L"rb");
        if (!d.file || !Look(d)) { Complain("This disk can't be read: " + d.name); if (&p == &paths.back() && disks.empty()) return false; continue; }
        disks.push_back(std::move(d));
    }
    if (disks.empty()) return false;
    Recall();
    wishes = Bytes(Option("mac_open"));
    if (wishes.size() <= 41 || wishes[40] == 0 || wishes[40] > 31 || 41u + wishes[40] != wishes.size()) wishes.clear();

    blockSize = (MacNeeds() + 0xFFFF) & ~0xFFFFu;
    block = (uint8_t*)VirtualAlloc((void*)0x310000000, blockSize, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (!block) block = (uint8_t*)VirtualAlloc(nullptr, blockSize, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE); // Moments of other days don't fit then.
    if (!block || !MacStart(block, blockSize, rom.data(), (unsigned)rom.size(), Date())) { Complain("The Mac can't start"); return false; }
    uint32_t n;
    auto section = Section(n);
    asleep.assign(section, section + n);
    asleep.insert(asleep.end(), block, block + blockSize);
    MacSize(&width, &height);
    picture.resize((size_t)width * height);
    Fresh(true);
    if (!wishes.empty() && !unseen) Complain("The startup disk has no Finder that can be passed by");
    return true;
}
RETRO_API bool retro_load_game_special(unsigned, const retro_game_info*, size_t) { return false; }
/// Quits the game as one does on a Mac, while nobody looks any more: some only write down what one reached when they are quit, and the Mac itself
/// has some of it in its memory. When the game asks something, or takes too long, the disks stay as they are now.
static void Quit()
{
    if (unseen || MacOff() || disks.empty() || disks[0].ours.empty() || Step() != Opened) return;
    auto since = GetTickCount64();
    std::vector<Blocks> were;
    for (auto& d : disks) were.push_back(d.changed);
    auto had = written;
    auto run = [&](int turns) { for (int i = 0; i < turns; i++) Silent(); };
    const uint8_t command = 0x37, q = 0x0C;
    for (int k = 0; k < 128; k++) MacKey(k, false);
    MacMouse(0, 0, false);
    run(4);
    MacKey(command, true); run(4);
    MacKey(q, true); run(5);
    MacKey(q, false); run(4);
    MacKey(command, false);
    bool done = false;
    int after = 0;
    for (int i = 0; i < 60 * 20 && !done && GetTickCount64() - since < 1200; i++)
    {
        Silent();
        int step = Step();
        if (step == Kept_) after++;
        done = MacOff() || after > 60;
    }
    if (say) say(RETRO_LOG_INFO, "the game was %s in %d ms", done ? "quit" : "left as it was", (int)(GetTickCount64() - since));
    if (done) return;
    for (size_t i = 0; i < disks.size(); i++) disks[i].changed = std::move(were[i]);
    written = had;
}
RETRO_API void retro_unload_game() { Quit(); Remember(); disks.clear(); others.clear(); }
RETRO_API unsigned retro_get_region() { return RETRO_REGION_NTSC; }
RETRO_API void retro_reset()
{
    if (say) say(RETRO_LOG_INFO, "the Mac is turned off and on");
    Remember();
    Fresh(true);
}

RETRO_API void retro_run()
{
    bool fresh = false;
    if (environment(RETRO_ENVIRONMENT_GET_VARIABLE_UPDATE, &fresh) && fresh) Choose();
    if (unseen) Hurry();
    poll();
    bool down[128] = {};
    for (auto& k : keys) if (input(0, RETRO_DEVICE_KEYBOARD, 0, k.from)) down[k.to] = true;
    for (auto& p : presses) if (Pad(p.button)) down[p.to] = true;
    if (!crossPoints) for (auto& p : cross) if (Pad(p.button)) down[p.to] = true;
    for (auto& k : keys) MacKey(k.to, down[k.to]); // Only what is new gets there.
    Point();
    for (auto& d : disks) if (d.drive < 0 && d.back > 0 && --d.back == 0) Insert(d);
    MacTick(Date());

    MacPicture(picture.data());
    video(picture.data(), width, height, (size_t)width * 4);
    unsigned count;
    auto heard = MacSound(&count);
    static std::vector<int16_t> sound;
    sound.resize((size_t)count * 2);
    for (unsigned i = 0; i < count; i++)
    {
        // Silence can lie anywhere on a Mac. It is brought to the middle, slowly enough that nobody hears it.
        float now = (heard[i] - 128) * 200.0f;
        after = now - before + 0.9985f * after;
        before = now;
        sound[i * 2] = sound[i * 2 + 1] = (int16_t)std::clamp(after, -32768.0f, 32767.0f);
    }
    if (count > 0) audio(sound.data(), count);

    if (written && ++quiet > 60) Remember();
    if (!disks[0].ours.empty() && Step() >= Left && Step() != Failed)
    {
        // The game was left. The Mac writes down what it still has to and turns itself off.
        for (int i = 0; i < 600 && !MacOff(); i++) { Silent(); if (Step() == Kept_ && i > 300) break; }
        Remember();
        environment(RETRO_ENVIRONMENT_SHUTDOWN, nullptr);
    }
    else if (MacOff()) { Remember(); environment(RETRO_ENVIRONMENT_SHUTDOWN, nullptr); }
}

// ---- Moments ----

struct Moment { uint32_t mark, stamp; uint64_t base, block; uint32_t section, size, disks, all; };
static Moment Now()
{
    Moment m{};
    m.mark = 0x324D4341;
    // The places are those of this very library, so with another one it is lost.
    m.stamp = ((IMAGE_NT_HEADERS*)((uint8_t*)&__ImageBase + __ImageBase.e_lfanew))->FileHeader.TimeDateStamp;
    m.base = (uint64_t)&__ImageBase;
    m.block = (uint64_t)block;
    Section(m.section);
    m.size = blockSize;
    m.disks = (uint32_t)disks.size();
    m.all = sizeof m + m.section + m.size;
    for (auto& d : disks) m.all += 8 + 24 + (uint32_t)(d.name.size() + (d.changed.size() + d.ours.size()) * 516);
    return m;
}

RETRO_API size_t retro_serialize_size() { return Now().all; }
RETRO_API bool retro_serialize(void* data, size_t size)
{
    auto m = Now();
    if (size < m.all) return false;
    std::vector<uint8_t> tail;
    for (auto& d : disks) { Put(tail, d.drive); Put(tail, d.back); Put(tail, d.name, d.size, d.changed); Put(tail, "", d.size, d.ours); }
    uint32_t n;
    auto section = Section(n);
    auto to = (uint8_t*)data;
    memcpy(to, &m, sizeof m); to += sizeof m;
    memcpy(to, section, n); to += n;
    memcpy(to, block, blockSize); to += blockSize;
    memcpy(to, tail.data(), tail.size());
    return true;
}
RETRO_API bool retro_unserialize(const void* data, size_t size)
{
    Moment was;
    auto now = Now();
    if (size < sizeof was) return false;
    memcpy(&was, data, sizeof was);
    if (was.mark != now.mark || was.stamp != now.stamp || was.base != now.base || was.block != now.block || was.section != now.section || was.size != now.size || was.disks != now.disks || was.all > size || was.all < sizeof was + was.section + was.size) return false;
    auto from = (const uint8_t*)data + sizeof was;
    Reader r{ from + was.section + was.size, was.all - sizeof was - was.section - was.size };
    std::vector<Kept> kept(disks.size()), ours(disks.size());
    std::vector<std::pair<int, int>> drives;
    for (size_t i = 0; i < disks.size(); i++)
    {
        auto drive = r.Take<int>(), back = r.Take<int>();
        drives.push_back({ drive, back });
        if (!r.Disk(kept[i]) || kept[i].name != disks[i].name || kept[i].size != disks[i].size || !r.Disk(ours[i])) return false;
    }
    // A desktop where the game could not be opened is no place to go back to: nobody came further from there.
    if (!wishes.empty() && ours[0].changed.empty() && memcmp(from + was.section + (MacMemory() - block) + 0x910, "\6Finder", 7) == 0) return false;
    uint32_t n;
    memcpy(Section(n), from, was.section);
    memcpy(block, from + was.section, was.size);
    for (size_t i = 0; i < disks.size(); i++) { disks[i].changed = std::move(kept[i].changed); disks[i].ours = std::move(ours[i].changed); disks[i].drive = drives[i].first; disks[i].back = drives[i].second; }
    written = true;
    quiet = 0;
    unseen = false;
    Choose(); // The speed is a wish of today.
    return true;
}
RETRO_API void retro_cheat_reset() {}
RETRO_API void retro_cheat_set(unsigned, bool, const char*) {}
RETRO_API void* retro_get_memory_data(unsigned) { return nullptr; }
RETRO_API size_t retro_get_memory_size(unsigned) { return 0; }
