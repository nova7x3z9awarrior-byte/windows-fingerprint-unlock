#pragma once
#include <windows.h>
#include <ntsecapi.h>
#include <credentialprovider.h>

// FINGER_KERB_INTERACTIVE_UNLOCK_LOGON is a Credential Provider sample structure;
// it is not declared by the Windows SDK headers.
typedef struct _FINGER_FINGER_KERB_INTERACTIVE_UNLOCK_LOGON
{
    KERB_INTERACTIVE_LOGON Logon;
    LUID LogonId;
} FINGER_KERB_INTERACTIVE_UNLOCK_LOGON;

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
