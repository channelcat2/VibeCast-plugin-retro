/*
 * Calls an emulator that runs inside of VibeCast so that it can fail alone. A damaged game makes some of them end the program (exit, abort) or
 * reach for memory that isn't there, and both would take VibeCast along. Here the first is turned away, the second is caught, and either way the
 * call returns to whoever made it, and says so. The emulator must not be used after that, for nobody knows in what state it is.
 * core\build-heavy.ps1 guard builds it.
 */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <intrin.h>
#include <malloc.h>
#include <stdint.h>

#define EXPORT __declspec(dllexport)
#define LEFT 0xE0000E11u /* It wanted to end the program. */
#define STUCK 0xE0000E12u /* It never came back. */

typedef intptr_t (*Function)(intptr_t, intptr_t, intptr_t, intptr_t);

/* Where a call began: all that is needed to be there again. */
typedef struct Place
{
    CONTEXT at;
    struct Place *before;
    void *base, *volatile first;
    volatile unsigned why;
    volatile int stuck;
    volatile uintptr_t where;
} Place;

/* What a thread is doing, for guard_free. */
typedef struct Work
{
    Place *volatile in;
    HANDLE thread;
} Work;

static __declspec(thread) Place *now;
static __declspec(thread) Work work;
static struct { uintptr_t from, to; } watched[256];
static volatile long many;

static BOOL ours(uintptr_t a)
{
    for (long i = 0; i < many && i < 256; i++) if (a >= watched[i].from && a < watched[i].to) return TRUE;
    return FALSE;
}

/* Where the stack of this thread begins. An emulator may have others: fibers. */
static void *base_now(void) { return (void*)__readgsqword(0x08); }

static __declspec(noreturn) void leave(Place *p)
{
    /* The processor keeps a stack of its own for each fiber, which only Windows can change. So it goes back to the first one, which waits in change_fiber. */
    if (base_now() != p->base && p->first) SwitchToFiber(p->first);
    RtlRestoreContext(&p->at, NULL);
    for (;;) Sleep(INFINITE);
}

/* Instead of SwitchToFiber. */
static void WINAPI change_fiber(void *to)
{
    if (now && base_now() == now->base) now->first = GetCurrentFiber();
    SwitchToFiber(to);
    if (now && now->why && base_now() == now->base) leave(now);
}

/* Instead of all that ends the program. */
static void stay(void)
{
    Place *p = now;
    /* A thread that the emulator made itself. */
    if (!p) for (;;) Sleep(INFINITE);
    p->why = LEFT;
    p->where = (uintptr_t)_ReturnAddress();
    leave(p);
}

static LONG CALLBACK fault(EXCEPTION_POINTERS *e)
{
    Place *p = now;
    HMODULE in = NULL;
    DWORD64 base;
    uintptr_t at = (uintptr_t)e->ExceptionRecord->ExceptionAddress;
    if (!p) return EXCEPTION_CONTINUE_SEARCH;
    if (p->stuck && e->ExceptionRecord->ExceptionCode == EXCEPTION_SINGLE_STEP)
    {
        p->why = STUCK;
        p->where = at;
        leave(p);
    }
    switch (e->ExceptionRecord->ExceptionCode)
    {
        case EXCEPTION_ACCESS_VIOLATION: case EXCEPTION_IN_PAGE_ERROR: case EXCEPTION_ILLEGAL_INSTRUCTION: case EXCEPTION_PRIV_INSTRUCTION:
        case EXCEPTION_INT_DIVIDE_BY_ZERO: case EXCEPTION_INT_OVERFLOW: case EXCEPTION_STACK_OVERFLOW: case EXCEPTION_DATATYPE_MISALIGNMENT: case EXCEPTION_BREAKPOINT: break;
        default: return EXCEPTION_CONTINUE_SEARCH;
    }
    /* Drivers and .NET have faults of their own, which they handle. The machine code that an emulator writes is in no file, and Windows knows nothing of it. */
    if (!ours(at))
    {
        if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)at, &in))
        {
            if (in != GetModuleHandleW(L"msvcrt.dll") && in != GetModuleHandleW(L"ucrtbase.dll") && in != GetModuleHandleW(L"vcruntime140.dll")) return EXCEPTION_CONTINUE_SEARCH;
        }
        else if (RtlLookupFunctionEntry(at, &base, NULL)) return EXCEPTION_CONTINUE_SEARCH;
    }
    p->why = e->ExceptionRecord->ExceptionCode;
    p->where = at;
    leave(p); /* Not by giving Windows another place to go on at, which it refuses where the processor keeps a stack of its own. */
}

/* The machine code of an emulator: no file has it, and Windows can't tell what it belongs to. */
static BOOL made(uintptr_t at, void **block)
{
    MEMORY_BASIC_INFORMATION m;
    DWORD64 base;
    if (!VirtualQuery((void*)at, &m, sizeof m) || m.Type == MEM_IMAGE || RtlLookupFunctionEntry(at, &base, NULL)) return FALSE;
    *block = m.AllocationBase;
    return TRUE;
}

/* The one of the thread that asks, for guard_free. */
EXPORT Work *guard_me(void)
{
    if (!work.thread) work.thread = OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT | THREAD_SET_CONTEXT, FALSE, GetCurrentThreadId());
    return &work;
}

/*
 * From another thread: whether that one is in the emulator's own code just now, and not waiting for a disk or having the driver make shaders.
 */
EXPORT int guard_busy(Work *w)
{
    CONTEXT c;
    void *block;
    int there;
    c.ContextFlags = CONTEXT_CONTROL;
    if (SuspendThread(w->thread) == (DWORD)-1) return 0;
    there = GetThreadContext(w->thread, &c);
    ResumeThread(w->thread);
    return there && (ours(c.Rip) || made(c.Rip, &block));
}

/*
 * From another thread: takes that one out of a call that doesn't end. 0 when it can't be done just now, such as while the emulator is in Windows,
 * a driver or VibeCast, which hold locks there. While the thread stands still, nothing may be called here that needs one.
 */
EXPORT int guard_free(Work *w)
{
    CONTEXT c;
    MEMORY_BASIC_INFORMATION m;
    void *block = NULL;
    int done = 0;
    Place *p;
    c.ContextFlags = CONTEXT_CONTROL;
    if (SuspendThread(w->thread) == (DWORD)-1) return 0;
    done = GetThreadContext(w->thread, &c);
    ResumeThread(w->thread);
    if (!done || !ours(c.Rip) && !made(c.Rip, &block)) return 0;
    done = 0;
    SuspendThread(w->thread);
    c.ContextFlags = CONTEXT_CONTROL;
    if ((p = w->in) && GetThreadContext(w->thread, &c) && (ours(c.Rip) || block && VirtualQuery((void*)c.Rip, &m, sizeof m) && m.AllocationBase == block))
    {
        /* It stops after its next step, in fault. Windows doesn't let anyone send it elsewhere from here. */
        p->stuck = 1;
        c.EFlags |= 0x100;
        done = SetThreadContext(w->thread, &c);
        if (!done) p->stuck = 0;
    }
    ResumeThread(w->thread);
    return done;
}

/* For every emulator once, right after it was loaded: from then on it can't end the program. */
EXPORT void guard_watch(HMODULE m)
{
    static const char *const ends[] = { "exit", "_exit", "abort", "_assert", "_wassert", "ExitProcess", "TerminateProcess" };
    static volatile long begun;
    uint8_t *b = (uint8_t*)m;
    IMAGE_NT_HEADERS *head = (IMAGE_NT_HEADERS*)(b + ((IMAGE_DOS_HEADER*)b)->e_lfanew);
    IMAGE_DATA_DIRECTORY d = head->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    long n;
    if (!InterlockedExchange(&begun, 1)) AddVectoredExceptionHandler(1, fault);
    if (ours((uintptr_t)b)) { /* Windows put another one where one was before. */ }
    else if ((n = many) < 256) { watched[n].from = (uintptr_t)b; watched[n].to = (uintptr_t)b + head->OptionalHeader.SizeOfImage; many = n + 1; }
    if (!d.Size) return;
    for (IMAGE_IMPORT_DESCRIPTOR *i = (IMAGE_IMPORT_DESCRIPTOR*)(b + d.VirtualAddress); i->Name; i++)
    {
        IMAGE_THUNK_DATA *name = (IMAGE_THUNK_DATA*)(b + (i->OriginalFirstThunk ? i->OriginalFirstThunk : i->FirstThunk)), *to = (IMAGE_THUNK_DATA*)(b + i->FirstThunk);
        for (; i->OriginalFirstThunk && name->u1.AddressOfData; name++, to++)
        {
            if (IMAGE_SNAP_BY_ORDINAL(name->u1.Ordinal)) continue;
            const char *called = (char*)((IMAGE_IMPORT_BY_NAME*)(b + name->u1.AddressOfData))->Name;
            void *instead = lstrcmpA(called, "SwitchToFiber") ? NULL : (void*)change_fiber;
            DWORD old;
            for (int k = 0; k < sizeof ends / sizeof *ends; k++) if (!lstrcmpA(called, ends[k])) instead = (void*)stay;
            if (!instead) continue;
            VirtualProtect(&to->u1.Function, sizeof to->u1.Function, PAGE_READWRITE, &old);
            to->u1.Function = (ULONGLONG)instead;
            VirtualProtect(&to->u1.Function, sizeof to->u1.Function, old, &old);
        }
    }
}

/* For one that failed and stays loaded: as the program ends, Windows would have it clean up, which fails as well. From now on it says yes and does nothing. */
EXPORT void guard_leave(HMODULE m)
{
    static const uint8_t yes[] = { 0xB8, 1, 0, 0, 0, 0xC3 }; /* mov eax, 1; ret */
    uint8_t *b = (uint8_t*)m, *start = b + ((IMAGE_NT_HEADERS*)(b + ((IMAGE_DOS_HEADER*)b)->e_lfanew))->OptionalHeader.AddressOfEntryPoint;
    DWORD old;
    if (start == b || !VirtualProtect(start, sizeof yes, PAGE_EXECUTE_READWRITE, &old)) return;
    memcpy(start, yes, sizeof yes);
    VirtualProtect(start, sizeof yes, old, &old);
    FlushInstructionCache(GetCurrentProcess(), start, sizeof yes);
}

/* 0 when the function came to its end. Else what stopped it, and where. */
#pragma optimize("", off)
EXPORT unsigned guard_call(Function f, intptr_t a, intptr_t b, intptr_t c, intptr_t d, intptr_t *result, uintptr_t *where)
{
    Place p;
    ULONG room = 0;
    p.before = now;
    /* What fault needs when the stack is full. */
    if (!p.before && SetThreadStackGuarantee(&room) && room < 0x8000) { room = 0x8000; SetThreadStackGuarantee(&room); }
    p.why = 0;
    p.stuck = 0;
    p.base = base_now();
    p.first = NULL;
    RtlCaptureContext(&p.at);
    /* The second time here is after a failure. */
    if (!p.why)
    {
        now = &p;
        work.in = &p;
        *result = f(a, b, c, d);
    }
    if (p.why == EXCEPTION_STACK_OVERFLOW) _resetstkoflw(); /* Else the next one would end the program. */
    now = p.before;
    work.in = now;
    *where = p.where;
    return p.why;
}
#pragma optimize("", on)
