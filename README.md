# LiveTask

A Microsoft To Do replacement for **Windows 10 Mobile (build 15063, ARM)** and **Windows 10 desktop (x64)**, built on the
[Microsoft Graph To Do API](https://learn.microsoft.com/graph/api/resources/todo-overview).

## Features

- Lists, plus **Important** and **Planned** smart views.
- Tasks with completion, importance, due date, reminder, notes and steps (checklist items).
- Sorting by creation date, due date, importance or name, and a collapsible "Completed" section.
- **Offline first.** Everything is cached on the device. Edits made offline are queued, combined where possible and uploaded when you reconnect.
- Background sync every 15 minutes and whenever an internet connection becomes available.
- A live tile showing overdue and due-today tasks, a badge count, and local toast reminders.
- An adaptive layout: a hamburger pane on phones and a docked pane on wide windows.

Recurring tasks keep their schedule but can't be edited in LiveTask; change them in Microsoft To Do.

## Repository layout

| Path | Contents |
|---|---|
| `LiveTask.Core/` | Shared project: models, Graph client, offline store and outbox, sync engine, tile content. No UWP dependencies. |
| `LiveTask.Core.Tests/` | xUnit tests (.NET 9) for the core, using a fake in-memory Graph. |
| `LiveTask/` | UWP app (min/target 10.0.15063): sign-in, pages, live tile, reminders, background sync. |

## 1. Register an app in Microsoft Entra

1. Go to the [Azure portal](https://portal.azure.com), open **Microsoft Entra ID**, then **App registrations**, then **New registration**.
2. Set **Supported account types** to *Accounts in any organizational directory and personal Microsoft accounts*.
3. Under **Authentication**, add the **Mobile and desktop applications** platform and select the redirect URI
   `https://login.microsoftonline.com/common/oauth2/nativeclient`.
4. Still under **Authentication**, set **Allow public client flows** to **Yes**.
5. Under **API permissions**, add the delegated Microsoft Graph permissions `Tasks.ReadWrite`, `User.Read` and `offline_access`.
6. Copy the **Application (client) ID** into `LiveTask/AppConfig.cs`:

   ```csharp
   public const string ClientId = "00000000-0000-0000-0000-000000000000";
   ```

Sign-in uses the OAuth 2.0 authorization-code flow with PKCE through `WebAuthenticationBroker`. The refresh token is stored on the device, encrypted with `DataProtectionProvider`.

## 2. Build

Requirements:

- Visual Studio 2017 (15.9) or 2019/2022 with the **Universal Windows Platform development** workload.
- The **Windows 10 SDK 10.0.15063** component.

Open `LiveTask.sln`, pick a platform (`ARM` for phones, `x64` for desktop) and build. From the command line:

```powershell
# Debug, x64
msbuild LiveTask\LiveTask.csproj /restore /p:Configuration=Debug /p:Platform=x64 /p:AppxBundle=Never

# Release bundle for x64 and ARM (.NET Native)
msbuild LiveTask\LiveTask.csproj /restore /p:Configuration=Release /p:Platform=x64
```

Run the core tests with:

```powershell
cd LiveTask.Core.Tests
dotnet test
```

## 3. Sign and deploy

Packages are unsigned unless you provide a certificate. To create a test certificate:

```powershell
$cert = New-SelfSignedCertificate -Type Custom -Subject "CN=LiveTask" -KeyUsage DigitalSignature `
  -FriendlyName "LiveTask test" -CertStoreLocation "Cert:\CurrentUser\My" `
  -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
Export-PfxCertificate -Cert $cert -FilePath LiveTask\LiveTask_TemporaryKey.pfx -Password (Read-Host -AsSecureString)
```

Then build with `/p:PackageCertificateKeyFile=LiveTask_TemporaryKey.pfx /p:PackageCertificatePassword=...`, or select the certificate in Visual Studio under **Package.appxmanifest**, then **Packaging**.
The subject must match the `Publisher` in `Package.appxmanifest` (`CN=LiveTask`). `.pfx` files are ignored by git.

**Desktop.** Turn on Developer Mode and press F5 in Visual Studio. Alternatively, trust the certificate under *Local Machine / Trusted People* and install the `.appxbundle` from `LiveTask\AppPackages`.

**Windows 10 Mobile.** Turn on Developer Mode on the phone (*Settings → Update & security → For developers*), including device discovery. Then do one of the following:

- Select **Device** with platform `ARM` in Visual Studio, connect over USB and deploy.
- Use the SDK tool:
  `WinAppDeployCmd install -file LiveTask_1.0.0.0_x64_arm.appxbundle -ip <phone-ip> -dependency <Dependencies\ARM\*.appx>`.
- Use the Windows Device Portal in a browser (`https://<phone-ip>`), then **Apps**, then **Install app**, and include the ARM dependency packages from `Dependencies\ARM`.

## Notes

- If the device is offline, signed out or the token has expired, your data stays readable and editable. A banner asks you to sign in again, and queued changes upload afterwards.
- Signing in with a *different* account discards the previous account's cache, including unsynced changes, so nothing is uploaded to the wrong mailbox.
- Flagged-email tasks are shown but can't be renamed or deleted as a list; the same applies to other well-known lists.
