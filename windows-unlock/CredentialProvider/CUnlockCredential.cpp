#include "CUnlockCredential.h"
#include "CUnlockProvider.h"
#include "Helpers.h"
#include "guid.h"
#include <shlwapi.h>

CUnlockCredential::CUnlockCredential(CUnlockProvider* pProvider)
    : _cRef(1)
    , _pProvider(pProvider)
    , _pCredEvents(nullptr)
    , _cpus(CPUS_INVALID)
{
    if (_pProvider)
    {
        _pProvider->AddRef();
    }
}

CUnlockCredential::~CUnlockCredential()
{
    if (_pCredEvents)
    {
        _pCredEvents->Release();
        _pCredEvents = nullptr;
    }
    if (_pProvider)
    {
        _pProvider->Release();
        _pProvider = nullptr;
    }
}

void CUnlockCredential::Initialize(CREDENTIAL_PROVIDER_USAGE_SCENARIO cpus)
{
    _cpus = cpus;
}

IFACEMETHODIMP_(ULONG) CUnlockCredential::AddRef()
{
    return InterlockedIncrement(&_cRef);
}

IFACEMETHODIMP_(ULONG) CUnlockCredential::Release()
{
    LONG cRef = InterlockedDecrement(&_cRef);
    if (cRef == 0)
    {
        delete this;
    }
    return cRef;
}

IFACEMETHODIMP CUnlockCredential::QueryInterface(REFIID riid, void** ppv)
{
    if (!ppv)
    {
        return E_INVALIDARG;
    }
    *ppv = nullptr;

    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_ICredentialProviderCredential))
    {
        *ppv = static_cast<ICredentialProviderCredential*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

IFACEMETHODIMP CUnlockCredential::Advise(ICredentialProviderCredentialEvents* pcpce)
{
    if (_pCredEvents)
    {
        _pCredEvents->Release();
        _pCredEvents = nullptr;
    }
    _pCredEvents = pcpce;
    if (_pCredEvents)
    {
        _pCredEvents->AddRef();
    }
    return S_OK;
}

IFACEMETHODIMP CUnlockCredential::UnAdvise()
{
    if (_pCredEvents)
    {
        _pCredEvents->Release();
        _pCredEvents = nullptr;
    }
    return S_OK;
}

IFACEMETHODIMP CUnlockCredential::SetSelected(BOOL* pbAutoLogon)
{
    if (pbAutoLogon)
    {
        *pbAutoLogon = (_pProvider && _pProvider->HasPendingCredentials()) ? TRUE : FALSE;
    }
    return S_OK;
}

IFACEMETHODIMP CUnlockCredential::SetDeselected()
{
    return S_OK;
}

IFACEMETHODIMP CUnlockCredential::GetFieldState(
    DWORD dwFieldID,
    CREDENTIAL_PROVIDER_FIELD_STATE* pcpfs,
    CREDENTIAL_PROVIDER_FIELD_INTERACTIVE_STATE* pcpfis)
{
    if (!pcpfs || !pcpfis)
    {
        return E_INVALIDARG;
    }

    *pcpfis = CPFIS_NONE;

    switch (dwFieldID)
    {
    case UFI_TILE_IMAGE:
    case UFI_LABEL:
        *pcpfs = CPFS_DISPLAY_IN_BOTH;
        return S_OK;
    case UFI_STATUS:
        *pcpfs = CPFS_DISPLAY_IN_SELECTED_TILE;
        return S_OK;
    default:
        return E_INVALIDARG;
    }
}

IFACEMETHODIMP CUnlockCredential::GetStringValue(DWORD dwFieldID, PWSTR* ppwsz)
{
    if (!ppwsz)
    {
        return E_INVALIDARG;
    }
    *ppwsz = nullptr;

    switch (dwFieldID)
    {
    case UFI_LABEL:
        return SHStrDupW(L"Mobile Fingerprint Unlock", ppwsz);
    case UFI_STATUS:
        return SHStrDupW(L"Scan fingerprint on your paired phone to unlock", ppwsz);
    default:
        return E_NOTIMPL;
    }
}

IFACEMETHODIMP CUnlockCredential::GetBitmapValue(DWORD /*dwFieldID*/, HBITMAP* phbmp)
{
    if (phbmp)
    {
        *phbmp = nullptr;
    }
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::GetCheckboxValue(DWORD /*dwFieldID*/, BOOL* /*pbChecked*/, PWSTR* /*ppwszLabel*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::GetSubmitButtonValue(DWORD /*dwFieldID*/, DWORD* /*pdwAdjacentTo*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::GetComboBoxValueCount(DWORD /*dwFieldID*/, DWORD* /*pcItems*/, DWORD* /*pdwSelectedItem*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::GetComboBoxValueAt(DWORD /*dwFieldID*/, DWORD /*dwIndex*/, PWSTR* /*ppwszItem*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::SetStringValue(DWORD /*dwFieldID*/, PCWSTR /*pwz*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::SetCheckboxValue(DWORD /*dwFieldID*/, BOOL /*bChecked*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::SetComboBoxSelectedValue(DWORD /*dwFieldID*/, DWORD /*dwSelectedItem*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::CommandLinkClicked(DWORD /*dwFieldID*/)
{
    return E_NOTIMPL;
}

IFACEMETHODIMP CUnlockCredential::GetSerialization(
    CREDENTIAL_PROVIDER_GET_SERIALIZATION_RESPONSE* pcpgsr,
    CREDENTIAL_PROVIDER_CREDENTIAL_SERIALIZATION* pcpcs,
    PWSTR* ppwszOptionalStatusText,
    CREDENTIAL_PROVIDER_STATUS_ICON* pcpsiOptionalStatusIcon)
{
    if (!pcpgsr || !pcpcs)
    {
        return E_INVALIDARG;
    }

    *pcpgsr = CPGSR_NO_CREDENTIAL_NOT_FINISHED;
    ZeroMemory(pcpcs, sizeof(*pcpcs));
    if (ppwszOptionalStatusText) *ppwszOptionalStatusText = nullptr;
    if (pcpsiOptionalStatusIcon) *pcpsiOptionalStatusIcon = CPSI_NONE;

    if (!_pProvider)
    {
        return E_UNEXPECTED;
    }

    std::wstring domain, username, password;
    if (!_pProvider->ConsumePendingCredentials(domain, username, password))
    {
        if (ppwszOptionalStatusText)
        {
            SHStrDupW(L"Waiting for mobile fingerprint...", ppwszOptionalStatusText);
        }
        return S_OK;
    }

    ULONG ulAuthPackage = 0;
    HRESULT hr = RetrieveNegotiateAuthPackage(&ulAuthPackage);
    if (SUCCEEDED(hr))
    {
        hr = KerbInteractiveUnlockLogonPack(
            _cpus,
            domain.c_str(),
            username.c_str(),
            password.c_str(),
            &pcpcs->rgbSerialization,
            &pcpcs->cbSerialization);

        if (SUCCEEDED(hr))
        {
            pcpcs->ulAuthenticationPackage = ulAuthPackage;
            pcpcs->clsidCredentialProvider = CLSID_FingerUnlockProvider;
            *pcpgsr = CPGSR_RETURN_CREDENTIAL_FINISHED;
        }
    }

    if (!password.empty())
    {
        SecureZeroMemory(&password[0], password.size() * sizeof(wchar_t));
    }
    return hr;
}

IFACEMETHODIMP CUnlockCredential::ReportResult(
    NTSTATUS ntsStatus,
    NTSTATUS /*ntsSubstatus*/,
    PWSTR* ppwszOptionalStatusText,
    CREDENTIAL_PROVIDER_STATUS_ICON* pcpsiOptionalStatusIcon)
{
    if (ppwszOptionalStatusText) *ppwszOptionalStatusText = nullptr;
    if (pcpsiOptionalStatusIcon) *pcpsiOptionalStatusIcon = CPSI_NONE;

    if (ntsStatus != 0 && ppwszOptionalStatusText)
    {
        SHStrDupW(L"Unlock rejected by Windows. Re-verify stored Windows password in FingerUnlockAgent.", ppwszOptionalStatusText);
        if (pcpsiOptionalStatusIcon)
        {
            *pcpsiOptionalStatusIcon = CPSI_ERROR;
        }
    }
    return S_OK;
}
