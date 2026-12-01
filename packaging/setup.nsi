!define DESCRIPTION "LumaCut installer"
!include "common.nsh"
!include "MUI2.nsh"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\LumaCut"
!define MARKER "LumaCut-install.ini"
!define SHORTCUT "$SMPROGRAMS\LumaCut\LumaCut.lnk"
!define APPDIR "app-${BUILD_ID}"
Name "LumaCut"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\LumaCut"
InstallDirRegKey HKCU "${ARP}" "InstallLocation"
SetCompress off
CRCCheck on
ShowInstDetails nevershow
ShowUninstDetails nevershow
!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Var integration
Var oldBuild
Var errorText

!macro RequireFreeKiB path required message
  System::Call 'kernel32::GetDiskFreeSpaceExW(w "${path}", *l .r1, p 0, p 0)i.r0'
  ${If} $0 == 0
    StrCpy $errorText "无法读取磁盘可用空间：${path}"
    Goto failed
  ${EndIf}
  System::Int64Op $1 / 1024
  Pop $1
  ${If} $1 L< ${required}
    StrCpy $errorText "${message}"
    Goto failed
  ${EndIf}
!macroend

Section "" ApplicationFiles
  ; A nonempty destination must already belong to LumaCut. Never claim a user's folder.
  ReadINIStr $oldBuild "$INSTDIR\${MARKER}" "LumaCut" "Build"
  ${If} $oldBuild == ""
    IfFileExists "$INSTDIR\*.*" 0 dest_ok
    StrCpy $errorText "请选择一个空文件夹。"
    Goto failed
  ${Else}
    ; Reject an upgrade while the previous editor still has its executable mapped.
    System::Call 'kernel32::CreateFileW(w "$INSTDIR\app-$oldBuild\LumaCut.exe", i 0xC0000000, i 0, p 0, i 3, i 0, p 0)p.r0'
    ${If} $0 P<> -1
      System::Call 'kernel32::CloseHandle(p r0)'
    ${ElseIf} ${FileExists} "$INSTDIR\app-$oldBuild\LumaCut.exe"
      StrCpy $errorText "请关闭正在运行的 LumaCut 后再安装。"
      Goto failed
    ${EndIf}
  ${EndIf}
dest_ok:
  ${If} $integration == 1
    ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
    ${If} $0 != ""
    ${AndIf} $0 != "$INSTDIR"
      StrCpy $errorText "LumaCut 已安装在 $0。请选择该目录更新，或卸载旧版后再更换位置。"
      Goto failed
    ${EndIf}
  ${EndIf}
  !insertmacro RequireFreeKiB "$TEMP" ${ARCHIVE_KIB} "临时文件夹所在磁盘空间不足：$TEMP"
  !insertmacro EmbedArchive
  CreateDirectory "$INSTDIR"
  ; Check after writing the temporary copy: if both paths are on one volume
  ; its remaining free space now excludes the compressed archive.
  !insertmacro RequireFreeKiB "$INSTDIR" ${SIZE_KIB} "安装磁盘空间不足，请选择其他位置或释放空间。"
  DetailPrint "正在展开 LumaCut…"
  ClearErrors
  ExecWait '"$PLUGINSDIR\payload.exe" /S /D=$INSTDIR\${APPDIR}' $0
  StrCpy $errorText "无法展开程序文件。请检查可用空间和目标文件夹的写入权限。"
  IfErrors failed
  IntCmp $0 0 0 failed failed
  IfFileExists "$INSTDIR\${APPDIR}\LumaCut.exe" 0 failed

  ; Run the old manifest only after the new version is ready. It knows exactly
  ; which files it owns, so exports saved in the previous version's folder survive.
  ${If} $oldBuild != ""
  ${AndIf} $oldBuild != "${BUILD_ID}"
    StrCpy $errorText "无法移除旧版本，请关闭 LumaCut 后重试。"
    ClearErrors
    ExecWait '"$INSTDIR\Uninstall-LumaCut.exe" /S _?=$INSTDIR' $0
    IfErrors failed
    IntCmp $0 0 0 failed failed
  ${EndIf}
  SetOutPath "$INSTDIR"
  ClearErrors
  WriteUninstaller "$INSTDIR\Uninstall-LumaCut.exe"
  WriteINIStr "$INSTDIR\${MARKER}" "LumaCut" "Build" "${BUILD_ID}"
  WriteINIStr "$INSTDIR\${MARKER}" "LumaCut" "Integration" "$integration"
  ${If} $integration == 1
    CreateDirectory "$SMPROGRAMS\LumaCut"
    CreateShortcut "${SHORTCUT}" "$INSTDIR\${APPDIR}\LumaCut.exe"
    WriteRegStr HKCU "${ARP}" "DisplayName" "LumaCut"
    WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${ARP}" "DisplayIcon" '"$INSTDIR\${APPDIR}\LumaCut.exe",0'
    WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall-LumaCut.exe"'
    WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall-LumaCut.exe" /S'
    WriteRegDWORD HKCU "${ARP}" "NoModify" 1
    WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
    WriteRegDWORD HKCU "${ARP}" "EstimatedSize" ${SIZE_KIB}
  ${EndIf}
  IfErrors 0 done
  StrCpy $errorText "无法完成安装。请检查目标文件夹和当前用户的写入权限。"
failed:
  MessageBox MB_ICONSTOP "$errorText" /SD IDOK
  SetErrorLevel 1
  Abort
done:
SectionEnd

Function .onInit
  SetShellVarContext current
  ; The directory page must show installed bytes, not the inner archive size.
  SectionSetSize ${ApplicationFiles} ${SIZE_KIB}
  StrCpy $integration 1
  ${GetParameters} $0
  ${GetOptions} $0 "/NOINTEGRATION" $1
  ${IfNot} ${Errors}
    StrCpy $integration 0
  ${EndIf}
FunctionEnd

Section "Uninstall"
  SetShellVarContext current
  ReadINIStr $0 "$INSTDIR\${MARKER}" "LumaCut" "Build"
  ${If} $0 != "${BUILD_ID}"
    SetErrorLevel 1
    Abort
  ${EndIf}
  ; Refuse to remove a running edition, even if the user started from Settings.
  System::Call 'kernel32::CreateFileW(w "$INSTDIR\${APPDIR}\LumaCut.exe", i 0xC0000000, i 0, p 0, i 3, i 0, p 0)p.r0'
  ${If} $0 P<> -1
    System::Call 'kernel32::CloseHandle(p r0)'
  ${ElseIf} ${FileExists} "$INSTDIR\${APPDIR}\LumaCut.exe"
    MessageBox MB_ICONSTOP "请关闭正在运行的 LumaCut 后再卸载。" /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  ReadINIStr $integration "$INSTDIR\${MARKER}" "LumaCut" "Integration"
  ${If} $integration == 1
    ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
    ${If} $0 == "$INSTDIR"
      Delete "${SHORTCUT}"
      RMDir "$SMPROGRAMS\LumaCut"
      DeleteRegKey HKCU "${ARP}"
    ${EndIf}
  ${EndIf}
  StrCpy $1 $INSTDIR
  StrCpy $INSTDIR "$1\${APPDIR}"
  !include "${CLEAN_FILES}"
  RMDir "$INSTDIR"
  StrCpy $INSTDIR $1
  Delete "$INSTDIR\${MARKER}"
  Delete "$INSTDIR\Uninstall-LumaCut.exe"
  SetOutPath "$TEMP"
  RMDir "$INSTDIR"
SectionEnd
