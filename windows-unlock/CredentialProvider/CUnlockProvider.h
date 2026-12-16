#pragma once
#include <windows.h>
#include <credentialprovider.h>
#include <string>
#include "CUnlockCredential.h"

class CUnlockProvider : public ICredentialProvider
{
public:
    CUnlockProvider();

    // IUnknown
    IFACEMETHODIMP_(ULONG) AddRef() override;
    IFACEMETHODIMP_(ULONG) Release() override;
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override;

    // ICredentialProvider
    IFACEMETHODIMP SetUsageScenario(CREDENTIAL_PROVIDER_USAGE_SCENARIO cpus, DWORD dwFlags) override;
    IFACEMETHODIMP SetSerialization(const CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION* pcpcs) override;
    IFACEMETHODIMP Advise(ICredentialProviderEvents* pcpe, UINT_PTR upAdviseContext) override;
    IFACEMETHODIMP UnAdvise() override;
    IFACEMETHODIMP GetFieldDescriptorCount(DWORD* pdwCount) override;
    IFACEMETHODIMP GetFieldDescriptorAt(DWORD dwIndex, CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR** ppcpfd) override;
    IFACEMETHODIMP GetCredentialCount(DWORD* pdwCount, DWORD* pdwDefault, BOOL* pbAutoLogonWithDefault) override;
    IFACEMETHODIMP GetCredentialAt(DWORD dwIndex, ICredentialProviderCredential** ppcpc) override;

    bool HasPendingCredentials() const;
    bool ConsumePendingCredentials(std::wstring& domain, std::wstring& username, std::wstring& password);

private:
    ~CUnlockProvider();

    static DWORD WINAPI PipeListenerThreadProc(LPVOID lpParam);
    void RunPipeListener();
    void StopPipeListener();

    LONG _cRef;
    CREDENTIAL_PROVIDER_USAGE_SCENARIO _cpus;
    ICredentialProviderEvents* _pCredProviderEvents;
    UINT_PTR _upAdviseContext;
    CUnlockCredential* _pCredential;

    HANDLE _hStopEvent;
    HANDLE _hListenerThread;

    CRITICAL_SECTION _cs;
    bool _hasPendingUnlock;
    std::wstring _pendingDomain;
    std::wstring _pendingUser;
    std::wstring _pendingPass;
};
