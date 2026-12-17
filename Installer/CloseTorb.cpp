#define UNICODE
#define _UNICODE
#include <windows.h>
#include <msiquery.h>
#include <vector>
#include <string>
#include <stdexcept>
#include <thread>
#include <exception>
#include "TorbWindow.h"
#include "SetupDesktop.h"

static constexpr DWORD CLOSE_TIMEOUT_MS = 20000;
static std::vector<BYTE> ReadTokenUser(HANDLE token) {
    DWORD size = 0;
    GetTokenInformation(token, TokenUser, nullptr, 0, &size);
    std::vector<BYTE> user(size);
    if (!GetTokenInformation(token, TokenUser, user.data(), size, &size)) throw std::runtime_error("Cannot read process owner");
    return user;
}
static std::vector<BYTE> ReadUser(HANDLE process) {
    HANDLE token = nullptr;
    if (!OpenProcessToken(process, TOKEN_QUERY, &token)) throw std::runtime_error("Cannot read process owner");
    try { auto user = ReadTokenUser(token); CloseHandle(token); return user; }
    catch (...) { CloseHandle(token); throw; }
}
static std::vector<BYTE> ReadEffectiveUser() {
    HANDLE token = nullptr;
    if (!OpenThreadToken(GetCurrentThread(), TOKEN_QUERY, TRUE, &token)) {
        if (GetLastError() == ERROR_NO_TOKEN) return ReadUser(GetCurrentProcess());
        throw std::runtime_error("Cannot read setup user");
    }
    try { auto user = ReadTokenUser(token); CloseHandle(token); return user; }
    catch (...) { CloseHandle(token); throw; }
}
static bool IsTorbProduct(const std::wstring& filename) {
    DWORD ignored = 0, length = GetFileVersionInfoSize(filename.c_str(), &ignored);
    if (!length) return false;
    std::vector<BYTE> version(length);
    if (!GetFileVersionInfo(filename.c_str(), 0, length, version.data())) return false;
    WORD* languages = nullptr; UINT count = 0;
    if (!VerQueryValue(version.data(), L"\\VarFileInfo\\Translation", reinterpret_cast<void**>(&languages), &count)) return false;
    for (UINT at = 0; at + 1 < count / sizeof(WORD); at += 2) {
        wchar_t query[80];
        swprintf_s(query, L"\\StringFileInfo\\%04x%04x\\ProductName", languages[at], languages[at + 1]);
        wchar_t* product = nullptr; UINT characters = 0;
        if (VerQueryValue(version.data(), query, reinterpret_cast<void**>(&product), &characters) && characters && wcscmp(product, L"TORB") == 0) return true;
    }
    return false;
}
static BOOL CALLBACK CollectTorbWindow(HWND window, LPARAM state) {
    if (!IsWindowVisible(window) || GetWindow(window, GW_OWNER) || GetWindowTextLength(window) == 0) return TRUE;
    DWORD id = 0; GetWindowThreadProcessId(window, &id);
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, id);
    if (!process) return TRUE;
    wchar_t file[32768]; DWORD length = ARRAYSIZE(file);
    bool isTarget = QueryFullProcessImageName(process, 0, file, &length) && _wcsicmp(wcsrchr(file, L'\\') ? wcsrchr(file, L'\\') + 1 : file, L"TORB.exe") == 0;
    if (isTarget) {
        try {
            auto current = ReadEffectiveUser(); auto owner = ReadUser(process);
            isTarget = EqualSid(reinterpret_cast<TOKEN_USER*>(current.data())->User.Sid, reinterpret_cast<TOKEN_USER*>(owner.data())->User.Sid) && IsTorbProduct(file);
        } catch (...) { CloseHandle(process); return FALSE; }
    }
    if (isTarget) reinterpret_cast<std::vector<TorbWindow>*>(state)->emplace_back(window, process);
    else CloseHandle(process);
    return TRUE;
}
static std::vector<TorbWindow> FindTorbWindows(MSIHANDLE install) {
    std::vector<TorbWindow> targets;
    SetupDesktop desktop(install);
    // MSI DLL actions run remotely; enumerate the initiating client desktop, never the service host desktop.
    if (!EnumDesktopWindows(desktop.handle, CollectTorbWindow, reinterpret_cast<LPARAM>(&targets))) throw std::runtime_error("Cannot inspect TORB windows");
    return targets;
}
static int Prompt(MSIHANDLE install, const wchar_t* message, UINT buttons) {
    PMSIHANDLE record = MsiCreateRecord(0);
    MsiRecordSetString(record, 0, message);
    return MsiProcessMessage(install, static_cast<INSTALLMESSAGE>(INSTALLMESSAGE_USER | buttons), record);
}
static bool HasRunningTargets(const std::vector<TorbWindow>& targets) {
    for (const auto& target : targets) if (WaitForSingleObject(target.process, 0) == WAIT_TIMEOUT) return true;
    return false;
}
static void RequestTorbClose(HDESK desktop, const std::vector<TorbWindow>& targets) {
    std::exception_ptr failure;
    std::thread sender([&] {
        try {
            // A remote MSI host cannot send window messages using another desktop's handles.
            if (!SetThreadDesktop(desktop)) throw std::runtime_error("Cannot attach close thread to setup desktop");
            for (const auto& target : targets) {
                if (WaitForSingleObject(target.process, 0) != WAIT_TIMEOUT) continue;
                DWORD owner = 0; GetWindowThreadProcessId(target.window, &owner);
                if (owner == GetProcessId(target.process) && !PostMessage(target.window, WM_CLOSE, 0, 0)) throw std::runtime_error("Cannot request normal TORB close");
            }
        } catch (...) { failure = std::current_exception(); }
    });
    sender.join();
    if (failure) std::rethrow_exception(failure);
}
static void Log(MSIHANDLE install, const wchar_t* message) {
    PMSIHANDLE record = MsiCreateRecord(0); MsiRecordSetString(record, 0, message);
    MsiProcessMessage(install, INSTALLMESSAGE_INFO, record);
}
static UINT CloseTorb(MSIHANDLE install) {
    Log(install, L"TORB setup: inspecting client desktop");
    auto targets = FindTorbWindows(install);
    Log(install, L"TORB setup: inspected target windows");
    if (targets.empty()) return ERROR_SUCCESS;
    wchar_t level[16]; DWORD size = ARRAYSIZE(level);
    MsiGetProperty(install, L"UILevel", level, &size);
    if (wcstol(level, nullptr, 10) < 5) return ERROR_INSTALL_USEREXIT;
    wchar_t removal[16]; DWORD removalSize = ARRAYSIZE(removal);
    MsiGetProperty(install, L"REMOVE", removal, &removalSize);
    const wchar_t* question = removal[0] ? L"TORBが起動中です。終了してアンインストールしてよろしいですか？\n「いいえ」で中止します。" : L"TORBが起動中です。\nTORBを終了して更新してよろしいですか？\n更新完了後にTORBを起動します。\n表示中のページは再起動後に復元しません。\n\n「いいえ」で更新を中止します。";
    Log(install, L"TORB setup: requesting close consent");
    int permission = Prompt(install, question, MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2);
    if (permission != IDYES) return ERROR_INSTALL_USEREXIT;
    do {
        SetupDesktop desktop(install);
        RequestTorbClose(desktop.handle, targets);
        ULONGLONG deadline = GetTickCount64() + CLOSE_TIMEOUT_MS;
        while (HasRunningTargets(targets) && GetTickCount64() < deadline) Sleep(100);
        if (!HasRunningTargets(targets)) return ERROR_SUCCESS;
    } while (Prompt(install, L"TORBがまだ終了していません。終了処理を待つか、手動で終了してください。\n強制終了は行いません。", MB_RETRYCANCEL | MB_ICONWARNING | MB_DEFBUTTON2) == IDRETRY);
    return ERROR_INSTALL_USEREXIT;
}
extern "C" __declspec(dllexport) UINT __stdcall CloseTorbForUpdate(MSIHANDLE install) {
    try { return CloseTorb(install); }
    catch (const std::exception& error) {
        PMSIHANDLE detail = MsiCreateRecord(0);
        std::string reason = std::string("TORB setup: ") + error.what() + "; Win32=" + std::to_string(GetLastError());
        MsiRecordSetStringA(detail, 0, reason.c_str()); MsiProcessMessage(install, INSTALLMESSAGE_INFO, detail);
        PMSIHANDLE record = MsiCreateRecord(0);
        MsiRecordSetString(record, 0, L"TORBの終了状態を安全に確認できないため、セットアップを中止しました。");
        MsiProcessMessage(install, INSTALLMESSAGE_ERROR, record);
        return ERROR_INSTALL_FAILURE;
    }
}

extern "C" __declspec(dllexport) UINT __stdcall LaunchUpdatedTorb(MSIHANDLE install) {
    try {
        wchar_t folder[32768] = {}; DWORD size = ARRAYSIZE(folder);
        if (MsiGetProperty(install, L"INSTALLFOLDER", folder, &size) != ERROR_SUCCESS || !folder[0]) return ERROR_INSTALL_FAILURE;
        std::wstring executable = std::wstring(folder) + L"TORB.exe";
        if (!IsTorbProduct(executable)) return ERROR_INSTALL_FAILURE;
        SetupDesktop clientDesktop(install);
        std::wstring desktop = clientDesktop.FullName();
        STARTUPINFO startup = {}; startup.cb = sizeof(startup); startup.lpDesktop = desktop.data();
        PROCESS_INFORMATION process = {};
        if (!CreateProcess(executable.c_str(), nullptr, nullptr, nullptr, FALSE, 0, nullptr, folder, &startup, &process)) return ERROR_INSTALL_FAILURE;
        CloseHandle(process.hThread); CloseHandle(process.hProcess);
        return ERROR_SUCCESS;
    } catch (...) { return ERROR_INSTALL_FAILURE; }
}
