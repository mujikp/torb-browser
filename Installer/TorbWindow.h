#pragma once
#include <windows.h>

struct TorbWindow {
    HWND window;
    HANDLE process;
    TorbWindow(HWND value, HANDLE owner) : window(value), process(owner) {}
    TorbWindow(TorbWindow&& value) noexcept : window(value.window), process(value.process) { value.process = nullptr; }
    TorbWindow(const TorbWindow&) = delete;
    ~TorbWindow() { if (process) CloseHandle(process); }
};
