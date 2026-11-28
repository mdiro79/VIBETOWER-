Unicode True
ManifestDPIAware true
ManifestSupportedOS Win10
Name "VibeTower"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\VibeTower"
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "x64.nsh"
!define MUI_ICON "../src/VibeTower/vibetower.ico"
!define MUI_UNICON "../src/VibeTower/vibetower.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\app\VibeTower.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!define MUI_WELCOMEPAGE_TEXT "Install VibeTower for this Windows account. Screen recording and format conversion are included. Setup works offline.$\r$\n$\r$\nVibeTower stores your personal library separately."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "VibeTower"
VIAddVersionKey "FileDescription" "VibeTower Windows x64 Installer"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "VibeTower contributors"

Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_ICONSTOP "VibeTower requires 64-bit Windows."
        Abort
    ${EndIf}
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\VibeTower.App") p .r0'
    StrCmp $0 0 notRunning
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_ICONSTOP "Close VibeTower from its tray menu before installing an update."
    Abort
notRunning:
FunctionEnd

Section "VibeTower" product
    SectionIn RO
    SetOutPath "$INSTDIR\app"
    File /r "${PUBLISH_FILES}"
    CreateDirectory "$SMPROGRAMS\VibeTower"
    CreateShortcut "$SMPROGRAMS\VibeTower\VibeTower.lnk" "$INSTDIR\app\VibeTower.exe"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "DisplayName" "VibeTower"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "DisplayIcon" "$INSTDIR\app\VibeTower.exe"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "NoModify" 1
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower" "NoRepair" 1
SectionEnd

Section "Create a desktop shortcut" desktopShortcut
    CreateShortcut "$DESKTOP\VibeTower.lnk" "$INSTDIR\app\VibeTower.exe"
SectionEnd

Function un.onInit
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\VibeTower.App") p .r0'
    StrCmp $0 0 notRunning
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_ICONSTOP "Close VibeTower from its tray menu before uninstalling."
    Abort
notRunning:
FunctionEnd

Section "Uninstall"
    Delete "$DESKTOP\VibeTower.lnk"
    Delete "$SMPROGRAMS\VibeTower\VibeTower.lnk"
    RMDir "$SMPROGRAMS\VibeTower"
    DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\VibeTower"
    RMDir /r "$INSTDIR\app"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
