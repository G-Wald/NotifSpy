# NotifSpy — Guide complet d'installation et packaging MSIX

---

## Etape 1 — Installer .NET 8 SDK

Tu as .NET 10, mais on a besoin du SDK 8 (les deux coexistent sans problème).

Telecharge ici → https://dotnet.microsoft.com/download/dotnet/8.0
Clique : SDK 8.0.x → Windows → x64 → Installer (.exe)

Apres installation, verifie :

    dotnet --list-sdks

Tu dois voir une ligne 8.0.xxx dans la liste.

---

## Etape 2 — Installer Visual Studio 2022

Le packaging MSIX (makeappx, certificat, manifest) est integre a VS.

1. Telecharge Visual Studio 2022 Community (gratuit)
   → https://visualstudio.microsoft.com/fr/vs/community/

2. Dans l'installateur, coche ces workloads :
   ✅ Developpement .NET Desktop
   ✅ Developpement de plateforme Windows universelle (UWP)

3. Dans "Composants individuels", verifie :
   ✅ SDK Windows 10/11 (10.0.19041 ou superieur)

---

## Etape 3 — Ouvrir le projet dans VS

1. Ouvre VS 2022
2. Fichier → Ouvrir → double-clique sur NotifSpy.csproj

### Ajouter le projet de packaging MSIX

Clic-droit sur la Solution → Ajouter → Nouveau projet
Cherche : "Windows Application Packaging Project"
Nomme-le : NotifSpy.Package

Dans ce nouveau projet :
- Clic-droit sur "Applications" → Add Reference → coche NotifSpy
- Ouvre Package.appxmanifest → onglet Capabilities → coche "User Notification Listener"

---

## Etape 4 — Creer et installer un certificat de dev

Dans PowerShell en administrateur :

    # Creer un certificat auto-signe
    $cert = New-SelfSignedCertificate `
        -Subject "CN=NotifSpyDev" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -Type CodeSigningCert

    # Exporter en .pfx
    Export-PfxCertificate `
        -Cert $cert `
        -FilePath "$env:USERPROFILE\Desktop\NotifSpy.pfx" `
        -Password (ConvertTo-SecureString -String "monmotdepasse" -Force -AsPlainText)

    # Installer dans Trusted People pour le sideloading
    Import-PfxCertificate `
        -FilePath "$env:USERPROFILE\Desktop\NotifSpy.pfx" `
        -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" `
        -Password (ConvertTo-SecureString -String "monmotdepasse" -Force -AsPlainText)

Dans VS → proprietes du projet NotifSpy.Package → Signing → selectionne ce .pfx

---

## Etape 5 — Compiler et lancer

Option A (recommande) : depuis VS
    1. Projet de demarrage = NotifSpy.Package
    2. Config : Debug → x64
    3. F5 → VS compile, package et deploie automatiquement

Option B : ligne de commande

    dotnet build -c Debug
    makeappx pack /d .\bin\Debug\net8.0-windows10.0.19041.0\ /p NotifSpy.msix
    signtool sign /fd SHA256 /a /f NotifSpy.pfx /p monmotdepasse NotifSpy.msix
    Add-AppxPackage -Path .\NotifSpy.msix

---

## Utilisation

| Action                    | Resultat                              |
|---------------------------|---------------------------------------|
| Lancer NotifSpy.exe       | Icone grise dans le system tray       |
| Double-clic sur l'icone   | Toggle ON / OFF le monitoring         |
| Clic droit sur l'icone    | Menu contextuel                       |
| Premier demarrage ON      | Windows affiche la popup de permission|

---

## Pourquoi MSIX est obligatoire ?

UserNotificationListener est une API WinRT protegee. Elle necessite que l'app
ait une identite de package (nom + publisher enregistre dans Windows).
Sans MSIX, RequestAccessAsync() leve une COMException APPMODEL_ERROR_NO_PACKAGE.

Le fichier Package.appxmanifest declare la capability "userNotificationListener"
qui autorise Windows a donner acces aux notifications des autres applications.

---

## Structure des fichiers

    NotifSpy/
    ├── NotifSpy.csproj           → Projet .NET 8 WinForms
    ├── Package.appxmanifest      → Manifeste MSIX (permissions, identite)
    ├── Program.cs                → Point d'entree
    ├── TrayApp.cs                → Logique tray + UserNotificationListener
    └── NotifLogForm.cs           → Popup de visualisation des notifs
