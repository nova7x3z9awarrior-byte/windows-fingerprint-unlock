#include "CUnlockProvider.h"
#include "Dll.h"
#include "Helpers.h"
#include <sddl.h>
#include <strsafe.h>
#include <new>
#include <vector>

namespace
{
    // These documented Credential Provider field GUIDs are not declared by
    // every Windows SDK revision, so define them locally.
    constexpr GUID CPFG_CREDENTIAL_PROVIDER_LOGO =
        { 0x2d837775, 0xf6cd, 0x464e, { 0xa7, 0x45, 0x48, 0x2f, 0xd0, 0xb4, 0x74, 0x93 } };
    constexpr GUID CPFG_CREDENTIAL_PROVIDER_LABEL =
        { 0x286bbff3, 0xbad4, 0x438f, { 0xb0, 0x07, 0x79, 0xb7, 0x26, 0x7c, 0x3d, 0x48 } };
    constexpr wchar_t kPipeName[] = L"\\\\.\\pipe\\FingerUnlockPipe";
    constexpr DWORD kUnlockMagic = 0x46554C4B; // 'FULK'
    constexpr DWORD kMaxFieldChars = 512;

    const CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR g_rgFieldDescriptors[UFI_NUM_FIELDS] =
    {
        { UFI_TILE_IMAGE, CPFT_TILE_IMAGE, const_cast<PWSTR>(L"FingerUnlock"), CPFG_CREDENTIAL_PROVIDER_LOGO },
        { UFI_LABEL, CPFT_LARGE_TEXT, const_cast<PWSTR>(L"Mobile Fingerprint Unlock"), CPFG_CREDENTIAL_PROVIDER_LABEL },
        { UFI_STATUS, CPFT_SMALL_TEXT, const_cast<PWSTR>(L"Status"), GUID_NULL }
    };

#pragma pack(push, 1)
    struct PipeUnlockHeader
    {
        DWORD magic;
        DWORD domainChars;
        DWORD userChars;
        DWORD passChars;
    };
#pragma pack(pop)
}

CUnlockProvider::CUnlockProvider()
    : _cRef(1)
    , _cpus(CPUS_INVALID)
    , _pCredProviderEvents(nullptr)
    , _upAdviseContext(0)
    , _pCredential(nullptr)
    , _hStopEvent(nullptr)
    , _hListenerThread(nullptr)
    , _hasPendingUnlock(false)
{
    DllAddRef();
    InitializeCriticalSection(&_cs);
}

CUnlockProvider::~CUnlockProvider()
{
    StopPipeListener();

    if (_pCredential)
    {
        _pCredential->Release();
        _pCredential = nullptr;
    }

    if (_pCredProviderEvents)
    {
        _pCredProviderEvents->Release();
        _pCredProviderEvents = nullptr;
    }

    EnterCriticalSection(&_cs);
    if (!_pendingPass.empty())
    {
        SecureZeroMemory(&_pendingPass[0], _pendingPass.size() * sizeof(wchar_t));
        _pendingPass.clear();
    }
    _pendingDomain.clear();
    _pendingUser.clear();
    _hasPendingUnlock = false;
    LeaveCriticalSection(&_cs);

    DeleteCriticalSection(&_cs);
    DllRelease();
}

IFACEMETHODIMP_(ULONG) CUnlockProvider::AddRef()
{
    return InterlockedIncrement(&_cRef);
}

IFACEMETHODIMP_(ULONG) CUnlockProvider::Release()
{
    LONG cRef = InterlockedDecrement(&_cRef);
    if (cRef == 0)
    {
        delete this;
    }
    return cRef;
}

IFACEMETHODIMP CUnlockProvider::QueryInterface(REFIID riid, void** ppv)
{
    if (!ppv)
    {
        return E_INVALIDARG;
    }
    *ppv = nullptr;

    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_ICredentialProvider))
    {
        *ppv = static_cast<ICredentialProvider*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

IFACEMETHODIMP CUnlockProvider::SetUsageScenario(CREDENTIAL_PROVIDER_USAGE_SCENARIO cpus, DWORD /*dwFlags*/)
{
    switch (cpus)
    {
    case CPUS_LOGON:
    case CPUS_UNLOCK_WORKSTATION:
        _cpus = cpus;
        if (!_pCredential)
        {
            _pCredential = new (std::nothrow) CUnlockCredential(this);
            if (!_pCredential)
            {
                return E_OUTOFMEMORY;
            }
            _pCredential->Initialize(_cpus);
        }
        return S_OK;

    case CPUS_CHANGE_PASSWORD:
    case CPUS_CREDUI:
    case CPUS_PLAP:
    default:
        return E_NOTIMPL;
    }
}

IFACEMETHODIMP CUnlockProvider::SetSerialization(const CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION* /*pcpcs*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockProvider::Advise(ICredentialProviderEvents* pcpe, UINT_PTR upAdviseContext)
{
    if (_pCredProviderEvents)
    {
        _pCredProviderEvents->Release();
        _pCredProviderEvents = nullptr;
    }

    _pCredProviderEvents = pcpe;
    if (_pCredProviderEvents)
    {
        _pCredProviderEvents->AddRef();
    }
    _upAdviseContext = upAdviseContext;

    if (!_hListenerThread)
    {
        _hStopEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (_hStopEvent)
        {
            _hListenerThread = CreateThread(nullptr, 0, PipeListenerThreadProc, this, 0, nullptr);
        }
    }

    return S_OK;
}

IFACEMETHODIMP CUnlockProvider::UnAdvise()
{
    StopPipeListener();

    if (_pCredProviderEvents)
    {
        _pCredProviderEvents->Release();
        _pCredProviderEvents = nullptr;
    }
    _upAdviseContext = 0;
    return S_OK;
}

IFACEMETHODIMP CUnlockProvider::GetFieldDescriptorCount(DWORD* pdwCount)
{
    if (!pdwCount)
    {
        return E_INVALIDARG;
    }
    *pdwCount = UFI_NUM_FIELDS;
    return S_OK;
}

IFACEMETHODIMP CUnlockProvider::GetFieldDescriptorAt(DWORD dwIndex, CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR** ppcpfd)
{
    if (!ppcpfd || dwIndex >= UFI_NUM_FIELDS)
    {
        return E_INVALIDARG;
    }
    return FieldDescriptorCoTaskMemCopy(g_rgFieldDescriptors[dwIndex], ppcpfd);
}

IFACEMETHODIMP CUnlockProvider::GetCredentialCount(DWORD* pdwCount, DWORD* pdwDefault, BOOL* pbAutoLogonWithDefault)
{
    if (!pdwCount || !pdwDefault || !pbAutoLogonWithDefault)
    {
        return E_INVALIDARG;
    }

    *pdwCount = _pCredential ? 1 : 0;
    *pdwDefault = _pCredential ? 0 : CREDENTIAL_PROVIDER_NO_DEFAULT;

    EnterCriticalSection(&_cs);
    *pbAutoLogonWithDefault = _hasPendingUnlock ? TRUE : FALSE;
    LeaveCriticalSection(&_cs);

    return S_OK;
}

IFACEMETHODIMP CUnlockProvider::GetCredentialAt(DWORD dwIndex, ICredentialProviderCredential** ppcpc)
{
    if (!ppcpc || dwIndex != 0 || !_pCredential)
    {
        return E_INVALIDARG;
    }
    return _pCredential->QueryInterface(IID_ICredentialProviderCredential, reinterpret_cast<void**>(ppcpc));
}

bool CUnlockProvider::HasPendingCredentials() const
{
    auto* pCs = const_cast<CRITICAL_SECTION*>(&_cs);
    EnterCriticalSection(pCs);
    bool has = _hasPendingUnlock;
    LeaveCriticalSection(pCs);
    return has;
}

bool CUnlockProvider::ConsumePendingCredentials(std::wstring& domain, std::wstring& username, std::wstring& password)
{
    bool hasCreds = false;
    EnterCriticalSection(&_cs);
    if (_hasPendingUnlock)
    {
        domain = _pendingDomain;
        username = _pendingUser;
        password = _pendingPass;

        if (!_pendingPass.empty())
        {
            SecureZeroMemory(&_pendingPass[0], _pendingPass.size() * sizeof(wchar_t));
            _pendingPass.clear();
        }
        _pendingDomain.clear();
        _pendingUser.clear();
        _hasPendingUnlock = false;
        hasCreds = true;
    }
    LeaveCriticalSection(&_cs);
    return hasCreds;
}

DWORD WINAPI CUnlockProvider::PipeListenerThreadProc(LPVOID lpParam)
{
    auto* pThis = static_cast<CUnlockProvider*>(lpParam);
    if (pThis)
    {
        pThis->RunPipeListener();
    }
    return 0;
}

void CUnlockProvider::StopPipeListener()
{
    if (_hStopEvent)
    {
        SetEvent(_hStopEvent);
    }
    if (_hListenerThread)
    {
        WaitForSingleObject(_hListenerThread, 3000);
        CloseHandle(_hListenerThread);
        _hListenerThread = nullptr;
    }
    if (_hStopEvent)
    {
        CloseHandle(_hStopEvent);
        _hStopEvent = nullptr;
    }
}

void CUnlockProvider::RunPipeListener()
{
    // Restrict Named Pipe access strictly to LocalSystem (SY) and Administrators (BA)
    PSECURITY_DESCRIPTOR pSD = nullptr;
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(
            L"D:(A;;GA;;;SY)(A;;GA;;;BA)",
            SDDL_REVISION_1,
            &pSD,
            nullptr))
    {
        return;
    }

    SECURITY_ATTRIBUTES sa = {};
    sa.nLength = sizeof(sa);
    sa.lpSecurityDescriptor = pSD;
    sa.bInheritHandle = FALSE;

    HANDLE hPipe = CreateNamedPipeW(
        kPipeName,
        PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED,
        PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT,
        4,
        256,
        4096,
        0,
        &sa);

    LocalFree(pSD);

    if (hPipe == INVALID_HANDLE_VALUE)
    {
        return;
    }

    HANDLE hIoEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!hIoEvent)
    {
        CloseHandle(hPipe);
        return;
    }

    while (WaitForSingleObject(_hStopEvent, 0) == WAIT_TIMEOUT)
    {
        OVERLAPPED ov = {};
        ov.hEvent = hIoEvent;
        ResetEvent(hIoEvent);

        BOOL connected = ConnectNamedPipe(hPipe, &ov);
        if (!connected)
        {
            DWORD err = GetLastError();
            if (err == ERROR_IO_PENDING)
            {
                HANDLE waitHandles[2] = { _hStopEvent, hIoEvent };
                DWORD waitRes = WaitForMultipleObjects(2, waitHandles, FALSE, INFINITE);
                if (waitRes != WAIT_OBJECT_0 + 1)
                {
                    CancelIo(hPipe);
                    break;
                }
            }
            else if (err != ERROR_PIPE_CONNECTED)
            {
                Sleep(100);
                continue;
            }
        }

        // Read unlock payload header
        PipeUnlockHeader hdr = {};
        DWORD bytesRead = 0;
        OVERLAPPED ovRead = {};
        ovRead.hEvent = hIoEvent;
        ResetEvent(hIoEvent);

        BOOL readOk = ReadFile(hPipe, &hdr, sizeof(hdr), &bytesRead, &ovRead);
        if (!readOk && GetLastError() == ERROR_IO_PENDING)
        {
            HANDLE waitHandles[2] = { _hStopEvent, hIoEvent };
            if (WaitForMultipleObjects(2, waitHandles, FALSE, 2000) == WAIT_OBJECT_0 + 1)
            {
                readOk = GetOverlappedResult(hPipe, &ovRead, &bytesRead, FALSE);
            }
            else
            {
                CancelIo(hPipe);
            }
        }

        BYTE ack = 0x00;
        if (readOk && bytesRead == sizeof(hdr) &&
            hdr.magic == kUnlockMagic &&
            hdr.domainChars <= kMaxFieldChars &&
            hdr.userChars > 0 && hdr.userChars <= kMaxFieldChars &&
            hdr.passChars <= kMaxFieldChars)
        {
            const DWORD totalChars = hdr.domainChars + hdr.userChars + hdr.passChars;
            const DWORD totalBytes = totalChars * sizeof(wchar_t);
            std::vector<wchar_t> buffer(totalChars, L'\0');

            DWORD payloadRead = 0;
            BOOL payloadOk = TRUE;
            if (totalBytes > 0)
            {
                OVERLAPPED ovPayload = {};
                ovPayload.hEvent = hIoEvent;
                ResetEvent(hIoEvent);

                payloadOk = ReadFile(hPipe, buffer.data(), totalBytes, &payloadRead, &ovPayload);
                if (!payloadOk && GetLastError() == ERROR_IO_PENDING)
                {
                    HANDLE waitHandles[2] = { _hStopEvent, hIoEvent };
                    if (WaitForMultipleObjects(2, waitHandles, FALSE, 2000) == WAIT_OBJECT_0 + 1)
                    {
                        payloadOk = GetOverlappedResult(hPipe, &ovPayload, &payloadRead, FALSE);
                    }
                    else
                    {
                        CancelIo(hPipe);
                    }
                }
            }

            if (payloadOk && payloadRead == totalBytes)
            {
                const wchar_t* pCursor = buffer.data();
                std::wstring domain(pCursor, hdr.domainChars);
                pCursor += hdr.domainChars;
                std::wstring user(pCursor, hdr.userChars);
                pCursor += hdr.userChars;
                std::wstring pass(pCursor, hdr.passChars);

                EnterCriticalSection(&_cs);
                if (!_pendingPass.empty())
                {
                    SecureZeroMemory(&_pendingPass[0], _pendingPass.size() * sizeof(wchar_t));
                }
                _pendingDomain = std::move(domain);
                _pendingUser = std::move(user);
                _pendingPass = std::move(pass);
                _hasPendingUnlock = true;
                LeaveCriticalSection(&_cs);

                ack = 0x01;
            }

            if (!buffer.empty())
            {
                SecureZeroMemory(buffer.data(), buffer.size() * sizeof(wchar_t));
            }
        }

        DWORD written = 0;
        OVERLAPPED ovWrite = {};
        ovWrite.hEvent = hIoEvent;
        ResetEvent(hIoEvent);
        BOOL writeOk = WriteFile(hPipe, &ack, 1, &written, &ovWrite);
        if (!writeOk && GetLastError() == ERROR_IO_PENDING)
        {
            HANDLE waitHandles[2] = { _hStopEvent, hIoEvent };
            if (WaitForMultipleObjects(2, waitHandles, FALSE, 2000) == WAIT_OBJECT_0 + 1)
            {
                GetOverlappedResult(hPipe, &ovWrite, &written, FALSE);
            }
            else
            {
                CancelIo(hPipe);
            }
        }
        FlushFileBuffers(hPipe);
        DisconnectNamedPipe(hPipe);

        if (ack == 0x01 && _pCredProviderEvents)
        {
            _pCredProviderEvents->CredentialsChanged(_upAdviseContext);
        }
    }

    CloseHandle(hIoEvent);
    CloseHandle(hPipe);
}
