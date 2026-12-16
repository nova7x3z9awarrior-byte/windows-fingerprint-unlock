#pragma once
#include <windows.h>
#include <ntsecapi.h>
#include <credentialprovider.h>

HRESULT FieldDescriptorCoTaskMemCopy(
    const CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR& rcpfd,
    CREDENTIAL_PROVIDER_FIELD_DESCRIPTOR** ppcpfd);

HRESULT RetrieveNegotiateAuthPackage(ULONG* pulAuthPackage);

HRESULT KerbInteractiveUnlockLogonPack(
    CREDENTIAL_PROVIDER_USAGE_SCENARIO cpus,
    PCWSTR pszDomain,
    PCWSTR pszUsername,
    PCWSTR pszPassword,
    BYTE** prgbSerialization,
    DWORD* pcbSerialization);
