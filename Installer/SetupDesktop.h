#pragma once
#include <windows.h>
#include <msiquery.h>
#include <string>
#include <vector>
#include <stdexcept>

struct SetupDesktop {
    HDESK handle = nullptr;
    DWORD client = 0;
    bool isClientFound = false;
    SetupDesktop(const SetupDesktop&) = delete;
    ~SetupDesktop() { if (handle) CloseDesktop(handle); }
    explicit SetupDesktop(MSIHANDLE install) {
        wchar_t value[32] = {}; DWORD size = ARRAYSIZE(value);
        MsiGetProperty(install, L"CLIENTPROCESSID", value, &size);
        client = wcstoul(value, nullptr, 10);
        if (client) {
            std::vector<std::wstring> names;
            EnumDesktops(GetProcessWindowStation(), CollectName, reinterpret_cast<LPARAM>(&names));
            for (const auto& name : names) {
                HDESK candidate = OpenDesktop(name.c_str(), 0, FALSE, DESKTOP_READOBJECTS | DESKTOP_WRITEOBJECTS | DESKTOP_ENUMERATE);
                if (!candidate) continue;
                EnumDesktopWindows(candidate, InspectWindow, reinterpret_cast<LPARAM>(this));
                if (isClientFound) { handle = candidate; break; }
                CloseDesktop(candidate);
            }
        }
        else {
            auto current = ReadName(GetThreadDesktop(GetCurrentThreadId()));
            handle = OpenDesktop(current.c_str(), 0, FALSE, DESKTOP_READOBJECTS | DESKTOP_WRITEOBJECTS | DESKTOP_ENUMERATE);
        }
        if (!handle) throw std::runtime_error("Cannot locate setup client desktop");
    }
    static BOOL CALLBACK InspectWindow(HWND window, LPARAM state) {
        auto* search = reinterpret_cast<SetupDesktop*>(state);
        DWORD owner = 0; GetWindowThreadProcessId(window, &owner);
        if (owner == search->client) { search->isClientFound = true; return FALSE; }
        return TRUE;
    }
    static BOOL CALLBACK CollectName(wchar_t* name, LPARAM state) {
        reinterpret_cast<std::vector<std::wstring>*>(state)->emplace_back(name); return TRUE;
    }
    static std::wstring ReadName(HDESK desktop) {
        DWORD size = 0; GetUserObjectInformation(desktop, UOI_NAME, nullptr, 0, &size);
        std::wstring name(size / sizeof(wchar_t), L'\0');
        if (!GetUserObjectInformation(desktop, UOI_NAME, name.data(), size, &size)) throw std::runtime_error("Cannot read setup desktop");
        name.resize(wcslen(name.c_str())); return name;
    }
    std::wstring FullName() const { return L"WinSta0\\" + ReadName(handle); }
};
