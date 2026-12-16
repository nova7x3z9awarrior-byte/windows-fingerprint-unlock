#include "Helpers.h"
#include <shlwapi.h>
#include <strsafe.h>

#ifndef STATUS_SUCCESS
#define STATUS_SUCCESS ((NTSTATUS)0x00000000L)
#endif

static void InitUnicodeStringOffset(
    UNICODE_STRING* pDest,
    PCWSTR pszSrc,
    BYTE* pBase,
    BYTE** ppCursor)
{
    if (!pszSrc || pszSrc[0] == L'\0')
    {
        pDest->Length = 0;
        pDest->MaximumLength = 0;
        pDest->Buffer = nullptr;
        return;
    }

    size_t cch = 0;
    StringCchLengthW(pszSrc, 1024, &cch);
    USHORT cbLen = static_cast<USHORT>(cch * sizeof(WCHAR));
    CopyMemory(*ppCursor, pszSrc, cbLen);
    pDest->Length = cbLen;
    pDest->MaximumLength = cbLen;
    pDest->Buffer = reinterpret_cast<PWSTR>(static_cast<ULONG_PTR>(*ppCursor - pBase));
    *ppCursor += cbLen;
}

HRESULT FieldDescriptorCoTaskMemCopy(
    const CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR& rcpfd,
    CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR** ppcpfd)
{
    *ppcpfd = nullptr;
    auto* pcpfd = static_cast<CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR*>(
        CoTaskMemAlloc(sizeof(CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR)));
    if (!pcpfd)
    {
        return E_OUTOFMEMORY;
    }

    pcpfd->dwFieldID = rcpfd.dwFieldID;
    pcpfd->cpft = rcpfd.cpft;
    pcpfd->guidFieldType = rcpfd.guidFieldType;
    pcpfd->pszLabel = nullptr;

    if (rcpfd.pszLabel)
    {
        HRESULT hr = SHStrDupW(rcpfd.pszLabel, &pcpfd->pszLabel);
        if (FAILED(hr))
        {
            CoTaskMemFree(pcpfd);
            return hr;
        }
    }

    *ppcpfd = pcpfd;
    return S_OK;
}

HRESULT RetrieveNegotiateAuthPackage(ULONG* pulAuthPackage)
{
    *pulAuthPackage = 0;
    HANDLE hLsa = nullptr;
    NTSTATUS status = LsaConnectUntrusted(&hLsa);
    if (status != STATUS_SUCCESS)
    {
        return HRESULT_FROM_NT(status);
    }

    LSA_STRING lsaPackageName;
    const char szName[] = "Negotiate";
    lsaPackageName.Buffer = const_cast<PCHAR>(szName);
    lsaPackageName.Length = static_cast<USHORT>(sizeof(szName) - 1);
    lsaPackageName.MaximumLength = static_cast<USHORT>(sizeof(szName));

    ULONG ulPackage = 0;
    status = LsaLookupAuthenticationPackage(hLsa, &lsaPackageName, &ulPackage);
    LsaDeregisterLogonProcess(hLsa);

    if (status != STATUS_SUCCESS)
    {
        return HRESULT_FROM_NT(status);
    }

    *pulAuthPackage = ulPackage;
    return S_OK;
}

HRESULT KerbInteractiveUnlockLogonPack(
    CREDENTIAL_PROVIDER_USAGE_SCENARIO cpus,
    PCWSTR pszDomain,
    PCWSTR pszUsername,
    PCWSTR pszPassword,
    BYTE** prgbSerialization,
    DWORD* pcbSerialization)
{
    *prgbSerialization = nullptr;
    *pcbSerialization = 0;

    size_t cchDomain = 0, cchUser = 0, cchPass = 0;
    if (pszDomain) StringCchLengthW(pszDomain, 256, &cchDomain);
    if (pszUsername) StringCchLengthW(pszUsername, 256, &cchUser);
    if (pszPassword) StringCchLengthW(pszPassword, 512, &cchPass);

    const DWORD cbStrings = static_cast<DWORD>((cchDomain + cchUser + cchPass) * sizeof(WCHAR));
    const DWORD cbHeader = (cpus == CPUS_UNLOCK_WORKSTATION)
        ? sizeof(FINGER_KERB_INTERACTIVE_UNLOCK_LOGON)
        : sizeof(KERB_INTERACTIVE_LOGON);
    const DWORD cbTotal = cbHeader + cbStrings;

    BYTE* pBuf = static_cast<BYTE*>(CoTaskMemAlloc(cbTotal));
    if (!pBuf)
    {
        return E_OUTOFMEMORY;
    }
    ZeroMemory(pBuf, cbTotal);

    KERB_INTERACTIVE_LOGON* pLogon = nullptr;
    if (cpus == CPUS_UNLOCK_WORKSTATION)
    {
        auto* pUnlock = reinterpret_cast<FINGER_KERB_INTERACTIVE_UNLOCK_LOGON*>(pBuf);
        pUnlock->Logon.MessageType = KerbWorkstationUnlockLogon;
        pLogon = &pUnlock->Logon;
    }
    else
    {
        pLogon = reinterpret_cast<KERB_INTERACTIVE_LOGON*>(pBuf);
        pLogon->MessageType = KerbInteractiveLogon;
    }

    BYTE* pCursor = pBuf + cbHeader;
    InitUnicodeStringOffset(&pLogon->LogonDomainName, pszDomain, pBuf, &pCursor);
    InitUnicodeStringOffset(&pLogon->UserName, pszUsername, pBuf, &pCursor);
    InitUnicodeStringOffset(&pLogon->Password, pszPassword, pBuf, &pCursor);

    *prgbSerialization = pBuf;
    *pcbSerialization = cbTotal;
    return S_OK;
}
