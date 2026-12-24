Unicode True
RequestExecutionLevel user
ManifestDPIAware true
AutoCloseWindow true
ShowInstDetails nevershow
SetCompressor /SOLID lzma
AllowSkipFiles off

!include MUI2.nsh
!include nsDialogs.nsh
!include LogicLib.nsh

!getdllversion "..\build\release\HiveVolume.exe" APP_VERSION_
!define VERSION "${APP_VERSION_1}.${APP_VERSION_2}.${APP_VERSION_3}"
!define PUBLISHER "heirofplums"
!define APP "$INSTDIR\HiveVolume.exe"
!define COMMAND '"$INSTDIR\HiveVolume.exe"'
!define REMOVER '"$INSTDIR\Uninstall.exe"'

; Test builds never register with Windows Startup or Installed Apps.
!ifdef TEST
  !include FileFunc.nsh
  !define PRODUCT "Hive Volume (setup test)"
  !define TESTROOT "Software\HiveVolume-Setup-Test"
  !define RUN "${TESTROOT}\Run"
  !define ARP "${TESTROOT}\Uninstall"
  !define SHORTCUT "$INSTDIR\Hive Volume.lnk"
  OutFile "..\build\HiveVolume-TestSetup.exe"
!else
  !define PRODUCT "Hive Volume"
  !define RUN "Software\Microsoft\Windows\CurrentVersion\Run"
  !define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\HiveVolume"
  !define SHORTCUT "$SMPROGRAMS\Hive Volume.lnk"
  OutFile "..\HiveVolume.Setup.${VERSION}.exe"
!endif

Name "${PRODUCT}"
BrandingText "${PUBLISHER}"
SetFont "Segoe UI" 9
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${PRODUCT}"
VIAddVersionKey "CompanyName" "${PUBLISHER}"
VIAddVersionKey "FileDescription" "${PRODUCT} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "2026 ${PUBLISHER}"

!define MUI_ICON "..\icons\HiveVolume.ico"
!define MUI_UNICON "..\icons\HiveVolume.ico"

Page custom Options OptionsLeave
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Var Startup
Var StartupOriginal
Var StartupLocked
Var StartupControl
Var LaunchControl
Var Launch

Function .onInit
  SetShellVarContext current
  SetRegView 64
  !ifdef TEST
    StrCpy $INSTDIR "$EXEDIR\HiveVolume-Test"
  !else
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Hive Volume"
  !endif

  ; Refuse to replace a copy or shortcut we did not install.
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ReadRegStr $1 HKCU "${ARP}" "UninstallString"
  ${If} $0 == ""
  ${AndIf} $1 == ""
    IfFileExists "${APP}" conflict
    IfFileExists "$INSTDIR\Uninstall.exe" conflict
    IfFileExists "${SHORTCUT}" conflict
  ${ElseIf} $0 != $INSTDIR
  ${OrIf} $1 != '${REMOVER}'
    Goto conflict
  ${EndIf}

  StrCpy $Startup ${BST_UNCHECKED}
  StrCpy $StartupLocked 0
  ReadRegStr $StartupOriginal HKCU "${RUN}" "HiveVolume"
  ${If} $StartupOriginal == '${COMMAND}'
    StrCpy $Startup ${BST_CHECKED}
  ${ElseIf} $StartupOriginal != ""
    ; A previous copy may have moved. Accept only our single quoted
    ; executable path, never a launcher or a command with arguments.
    StrCpy $1 $StartupOriginal "" 1
    StrCpy $1 $1 -1
    StrCpy $2 $1 2 1
    StrCpy $3 $1 "" -15
    System::Call 'shlwapi::StrChrW(w r1, i 34) p.r4'
    System::Call 'shlwapi::PathGetDriveNumberW(w r1) i.r5'
    ${If} $StartupOriginal == '"$1"'
    ${AndIf} $2 == ":\"
    ${AndIf} $3 == "\HiveVolume.exe"
    ${AndIf} $4 P= 0
    ${AndIf} $5 >= 0
      StrCpy $Startup ${BST_CHECKED}
    ${Else}
      StrCpy $StartupLocked 1
    ${EndIf}
  ${EndIf}
  !ifdef TEST
    ${GetParameters} $0
    ${GetOptions} "$0" "/STARTUP=" $1
    ${IfNot} ${Errors}
      StrCpy $Startup $1
    ${EndIf}
  !endif
  Return
  conflict:
    MessageBox MB_OK|MB_ICONEXCLAMATION "A conflicting Hive Volume installation or Start menu shortcut already exists. Move that copy or remove it before running Setup." /SD IDOK
    Abort
FunctionEnd

Function Options
  !insertmacro MUI_HEADER_TEXT "${PRODUCT}" "Version ${VERSION}"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Quit
  ${EndIf}
  ${NSD_SetText} $mui.Button.Next "&Install"
  ${NSD_CreateLabel} 0 10u 100% 14u "Install location"
  Pop $0
  SendMessage $0 ${WM_SETFONT} $mui.Header.Text.Font 0
  ${NSD_CreateLabel} 0 28u 100% 30u "$INSTDIR"
  Pop $0
  ${NSD_CreateHLine} 0 65u 100% 1u ""
  Pop $0
  ${NSD_CreateCheckBox} 0 80u 100% 14u "&Start Hive Volume when I sign in to Windows"
  Pop $StartupControl
  ${NSD_SetState} $StartupControl $Startup
  ${If} $StartupLocked == 1
    EnableWindow $StartupControl 0
    ${NSD_SetText} $StartupControl "A custom startup command is already registered"
  ${EndIf}
  ${NSD_CreateCheckBox} 0 103u 100% 14u "&Launch Hive Volume after setup"
  Pop $LaunchControl
  !ifdef TEST
    EnableWindow $LaunchControl 0
  !else
    ${IfNot} ${FileExists} "${APP}"
      Call IsRunning
    ${Else}
      ; An upgrade requires the installed copy to exit before replacement.
      StrCpy $0 0
    ${EndIf}
    ${If} $0 != 0
      EnableWindow $LaunchControl 0
      ${NSD_SetText} $LaunchControl "Hive Volume is already running"
    ${Else}
      ${NSD_Check} $LaunchControl
    ${EndIf}
  !endif
  nsDialogs::Show
FunctionEnd

Function OptionsLeave
  ${NSD_GetState} $StartupControl $Startup
  ${NSD_GetState} $LaunchControl $Launch
FunctionEnd

!ifndef TEST
Function IsRunning
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\HiveVolume.5f262bef") p.r0'
  ${If} $0 P<> 0
    System::Call 'kernel32::CloseHandle(p r0)'
    StrCpy $0 1
  ${EndIf}
FunctionEnd

Function .onInstSuccess
  IfSilent done
  ${If} $Launch == ${BST_CHECKED}
    Call IsRunning
    ${If} $0 == 0
      HideWindow
      Exec '${COMMAND}'
    ${EndIf}
  ${EndIf}
  done:
FunctionEnd
!endif

!macro RequireClosed
  !ifndef TEST
    retry:
      System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\HiveVolume.5f262bef") p.r0'
      ${If} $0 P<> 0
        System::Call 'kernel32::CloseHandle(p r0)'
        MessageBox MB_RETRYCANCEL|MB_ICONINFORMATION "Hive Volume is running. Right-click its tray icon, choose Quit, then click Retry." /SD IDCANCEL IDRETRY retry
        Abort
      ${EndIf}
  !endif
!macroend

Section "Install"
  SetDetailsPrint none
  ${If} ${FileExists} "${APP}"
    !insertmacro RequireClosed
  ${EndIf}
  ClearErrors
  SetOutPath "$INSTDIR"
  IfErrors failed
  File "..\build\release\HiveVolume.exe"
  IfErrors failed
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  IfErrors failed

  WriteRegStr HKCU "${ARP}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKCU "${ARP}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "UninstallString" '${REMOVER}'
  WriteRegStr HKCU "${ARP}" "DisplayIcon" '${COMMAND},0'
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  CreateShortCut "${SHORTCUT}" "${APP}"
  IfErrors failed

  ; Discard the obsolete icon preference on upgrades.
  DeleteRegValue HKCU "${ARP}" "HiveVolumeIcon"
  ClearErrors

  ; Recheck in case another process changed startup while Setup was open.
  ReadRegStr $0 HKCU "${RUN}" "HiveVolume"
  ClearErrors
  ${If} $StartupLocked == 0
  ${AndIf} $0 == $StartupOriginal
    ${If} $Startup == ${BST_CHECKED}
      WriteRegStr HKCU "${RUN}" "HiveVolume" '${COMMAND}'
    ${ElseIf} $0 != ""
      DeleteRegValue HKCU "${RUN}" "HiveVolume"
    ${EndIf}
  ${EndIf}
  IfErrors failed
  System::Call 'shell32::SHChangeNotify(i 0x2000, i 5, w "${APP}", p 0)'
  Goto done
  failed:
    Abort "Could not finish installing Hive Volume. Check your permissions and try again."
  done:
SectionEnd

Function un.onInit
  SetShellVarContext current
  SetRegView 64
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ReadRegStr $1 HKCU "${ARP}" "UninstallString"
  ${If} $0 != $INSTDIR
  ${OrIf} $1 != '${REMOVER}'
    MessageBox MB_OK|MB_ICONEXCLAMATION "The registered Hive Volume installation does not match this folder. Nothing has been removed." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Section "Uninstall"
  !insertmacro RequireClosed
  ClearErrors
  Delete "${APP}"
  IfErrors 0 +2
    Abort "Cannot remove Hive Volume. Close the app and try again."
  Delete "${SHORTCUT}"
  ReadRegStr $0 HKCU "${RUN}" "HiveVolume"
  ${If} $0 == '${COMMAND}'
    DeleteRegValue HKCU "${RUN}" "HiveVolume"
  ${EndIf}
  DeleteRegKey HKCU "${ARP}"
  !ifdef TEST
    ; /ifempty only checks for subkeys, not remaining values.
    ClearErrors
    EnumRegValue $1 HKCU "${RUN}" 0
    ${If} ${Errors}
      DeleteRegKey /ifempty HKCU "${RUN}"
    ${EndIf}
    DeleteRegKey /ifempty HKCU "${TESTROOT}"
  !endif
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
