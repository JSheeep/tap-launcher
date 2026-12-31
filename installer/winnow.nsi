; Builds WinnowSetup.exe. Installs for the current user only, so it never needs administrator rights.
; makensis -DVERSION=0.3.0 -DFILES=<published folder> -DOUT=<setup.exe> winnow.nsi
Unicode true
!include MUI2.nsh
!include FileFunc.nsh
!define NAME "Winnow"
!define EXE "Winnow.exe"
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\Winnow"

Name "${NAME}"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\Winnow"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "${NAME}"
VIAddVersionKey FileDescription "${NAME} Setup"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey CompanyName "JSheeep"
VIAddVersionKey LegalCopyright "Copyright (c) 2026 JSheeep. MIT License."

!define MUI_ICON "../assets/winnow.ico"
!define MUI_UNICON "../assets/winnow.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "side.bmp"
!define MUI_FINISHPAGE_TITLE "${NAME} is installed"
!define MUI_FINISHPAGE_TEXT "Press the Windows key to open it. Ctrl+Esc still opens the regular Start menu."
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

!macro CloseOne name
  ; Ask a running copy to close, then wait up to ten seconds for it.
  System::Call 'kernel32::OpenEvent(i 2, i 0, t "${name}.Quit") p .r0'
  ${If} $0 P<> 0
    System::Call 'kernel32::SetEvent(p r0)'
    System::Call 'kernel32::CloseHandle(p r0)'
  ${EndIf}
  StrCpy $1 0
  ${Do}
    System::Call 'kernel32::OpenMutex(i 0x100000, i 0, t "${name}.Single") p .r0'
    ${If} $0 P= 0
      ${Break}
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    Sleep 200
    IntOp $1 $1 + 1
  ${LoopUntil} $1 > 50
!macroend
!macro CloseRunning un
Function ${un}CloseRunning
  !insertmacro CloseOne "Winnow"
  !insertmacro CloseOne "Winnow.Guard" ; the little helper that watches it
  !insertmacro CloseOne "Tap.Launcher" ; what it was called before 0.12
  Sleep 300
FunctionEnd
!macroend
!insertmacro CloseRunning ""
!insertmacro CloseRunning "un."

; Takes over from Tap Launcher. Its settings are moved by the app itself.
Function ReplaceTap
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Tap"
  ${If} $0 != ""
    Call StartWithWindows
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Tap"
  ${EndIf}
  ${If} ${FileExists} "$LOCALAPPDATA\Programs\Tap Launcher\TapLauncher.exe"
    StrCpy $1 0
    ${Do}
      RMDir /r "$LOCALAPPDATA\Programs\Tap Launcher"
      ${IfNot} ${FileExists} "$LOCALAPPDATA\Programs\Tap Launcher\TapLauncher.exe"
        ${Break}
      ${EndIf}
      Sleep 500
      IntOp $1 $1 + 1
    ${LoopUntil} $1 > 10
  ${EndIf}
  Delete "$SMPROGRAMS\Tap Launcher.lnk"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\TapLauncher"
FunctionEnd

Function StartWithWindows
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Winnow" '"$INSTDIR\${EXE}" --quiet'
FunctionEnd

Section
  Call CloseRunning
  SetOutPath "$INSTDIR"
  SetOverwrite on
  ; Older versions came with these, and nothing uses them any more.
  Delete "$INSTDIR\System.Windows.Forms*.dll"
  Delete "$INSTDIR\WindowsFormsIntegration.dll"
  Delete "$INSTDIR\Microsoft.VisualBasic*.dll"
  Delete "$INSTDIR\mscordaccore*.dll"
  File /r "${FILES}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\winnow.ico"
  WriteRegStr HKCU "${UNINST}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${UNINST}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST}" "DisplayIcon" "$INSTDIR\winnow.ico"
  WriteRegStr HKCU "${UNINST}" "Publisher" "JSheeep"
  WriteRegStr HKCU "${UNINST}" "URLInfoAbout" "https://github.com/JSheeep/winnow"
  WriteRegStr HKCU "${UNINST}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINST}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINST}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINST}" "EstimatedSize" "$0"
  Call ReplaceTap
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
  ; The taskbar goes back to how it was before Winnow.
  ExecWait '"$INSTDIR\${EXE}" --restore'
  SetOutPath "$TEMP"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  ; Everything in this folder came from the installer. Settings in %APPDATA%\Winnow are left alone.
  RMDir /r "$LOCALAPPDATA\Programs\Winnow"
  RMDir /r "$LOCALAPPDATA\Winnow\update"
  RMDir /r "$LOCALAPPDATA\Winnow\translate"
  RMDir /r "$LOCALAPPDATA\Winnow\ai"
  RMDir "$LOCALAPPDATA\Winnow"
  DeleteRegKey HKCU "${UNINST}"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Winnow"
SectionEnd
