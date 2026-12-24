; Builds TapLauncherSetup.exe. Installs for the current user only, so it never needs administrator rights.
; makensis -DVERSION=0.3.0 -DFILES=<published folder> -DOUT=<setup.exe> tap.nsi
Unicode true
!include MUI2.nsh
!include FileFunc.nsh
!define NAME "Tap Launcher"
!define EXE "TapLauncher.exe"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\TapLauncher"

Name "${NAME}"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\Tap Launcher"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "${NAME}"
VIAddVersionKey FileDescription "${NAME} Setup"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey LegalCopyright ""

!define MUI_ICON "../assets/tap.ico"
!define MUI_UNICON "../assets/tap.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "side.bmp"
!define MUI_FINISHPAGE_TITLE "${NAME} is installed"
!define MUI_FINISHPAGE_TEXT "Tap the Windows key to open it. Ctrl+Esc still opens the regular Start menu."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Open ${NAME}"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Start with Windows"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION StartWithWindows
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!macro CloseRunning un
Function ${un}CloseRunning
  ; Ask a running copy to close, then wait up to ten seconds for it.
  System::Call 'kernel32::OpenEvent(i 2, i 0, t "Tap.Launcher.Quit") p .r0'
  ${If} $0 P<> 0
    System::Call 'kernel32::SetEvent(p r0)'
    System::Call 'kernel32::CloseHandle(p r0)'
  ${EndIf}
  StrCpy $1 0
  ${Do}
    System::Call 'kernel32::OpenMutex(i 0x100000, i 0, t "Tap.Launcher.Single") p .r0'
    ${If} $0 P= 0
      ${Break}
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    Sleep 200
    IntOp $1 $1 + 1
    ${If} $1 = 15
      ; The first zip versions (0.1 and 0.2) don't know how to be asked.
      nsExec::Exec 'taskkill /IM Tap.exe /F'
      Pop $2
    ${EndIf}
  ${LoopUntil} $1 > 50
  Sleep 300
FunctionEnd
!macroend
!insertmacro CloseRunning ""
!insertmacro CloseRunning "un."

Function StartWithWindows
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Tap" '"$INSTDIR\${EXE}" --quiet'
FunctionEnd

Section
  Call CloseRunning
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File /r "${FILES}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\tap.ico"
  WriteRegStr HKCU "${UNINST}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${UNINST}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST}" "DisplayIcon" "$INSTDIR\tap.ico"
  WriteRegStr HKCU "${UNINST}" "Publisher" "JSheeep"
  WriteRegStr HKCU "${UNINST}" "URLInfoAbout" "https://github.com/JSheeep/tap-launcher"
  WriteRegStr HKCU "${UNINST}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINST}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINST}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINST}" "EstimatedSize" "$0"
SectionEnd

Function .onInstSuccess
  ; An update from inside the app: open the new version straight away.
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/UPDATE" $1
  ${IfNot} ${Errors}
    Exec '"$INSTDIR\${EXE}" --updated'
  ${EndIf}
FunctionEnd

Section Uninstall
  Call un.CloseRunning
  SetOutPath "$TEMP"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  ; Everything in this folder came from the installer. Settings in %APPDATA%\Tap are left alone.
  RMDir /r "$LOCALAPPDATA\Programs\Tap Launcher"
  RMDir /r "$LOCALAPPDATA\Tap\update"
  RMDir "$LOCALAPPDATA\Tap"
  DeleteRegKey HKCU "${UNINST}"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Tap"
SectionEnd
