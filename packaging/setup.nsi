!define DESCRIPTION "LumaCut installer"
!include "common.nsh"
!include "MUI2.nsh"
!include "nsDialogs.nsh"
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
Page custom ChooseFolder ApplyFolder
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Var integration
Var oldBuild
Var errorText
Var folderEdit
Var folderPreview
Var resolvedFolder

; Only the interactive page interprets a selection as a parent. The silent
; /D destination is passed straight through by NSIS without visiting the page.
Function ChooseFolder
  !insertmacro MUI_HEADER_TEXT "安装位置" "选择用于存放 LumaCut 的文件夹。"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}
  ${NSD_CreateLabel} 0 5u 100% 12u "文件夹"
  Pop $0
  ${NSD_CreateDirRequest} 0 20u 77% 14u "$INSTDIR"
  Pop $folderEdit
  ${NSD_OnChange} $folderEdit UpdateFolder
  ${NSD_CreateBrowseButton} 80% 19u 20% 16u "浏览…"
  Pop $0
  ${NSD_OnClick} $0 BrowseFolder
  ${NSD_CreateLabel} 0 47u 100% 36u ""
  Pop $folderPreview
  IntOp $1 ${SIZE_KIB} * 10
  IntOp $1 $1 + 512
  IntOp $1 $1 / 1024
  IntOp $0 $1 / 10
  IntOp $1 $1 % 10
  ${NSD_CreateLabel} 0 99u 100% 14u "所需空间：$0.$1 MiB"
  Pop $0
  Call ResolveFolder
  nsDialogs::Show
FunctionEnd

Function UpdateFolder
  Pop $0
  Call ResolveFolder
FunctionEnd

Function BrowseFolder
  Pop $0
  ${NSD_GetText} $folderEdit $1
  nsDialogs::SelectFolderDialog "选择文件夹" "$1"
  Pop $0
  ${If} $0 != error
    ${NSD_SetText} $folderEdit "$0"
  ${EndIf}
FunctionEnd

Function ResolveFolder
  StrCpy $resolvedFolder ""
  ${NSD_GetText} $folderEdit $0
  StrCpy $1 $0 2
  ${If} $1 != "\\"
    StrCpy $1 $0 2 1
    StrCmp $1 ":\" 0 invalid_folder
  ${EndIf}
  ; NSIS GetFullPathName needs an existing directory; the picker must also
  ; resolve new folders without creating anything before Install is pressed.
  System::Call 'kernel32::GetFullPathNameW(w r0, i ${NSIS_MAX_STRLEN}, w .r2, p 0)i.r1'
  IntCmp $1 0 invalid_folder invalid_folder
  IntCmp $1 ${NSIS_MAX_STRLEN} invalid_folder 0 invalid_folder
  StrCpy $0 $2
trim_slash:
  StrCpy $1 $0 1 -1
  StrCmp $1 "\" 0 check_leaf
  StrCpy $0 $0 -1
  Goto trim_slash
check_leaf:
  ${GetFileName} "$0" $1
  StrCmp $1 "LumaCut" use_folder
  ReadINIStr $1 "$0\${MARKER}" "LumaCut" "Build"
  StrCmp $1 "" 0 use_folder
  StrCpy $0 "$0\LumaCut"
use_folder:
  StrCpy $resolvedFolder $0
  ${NSD_SetText} $folderPreview "安装到：$resolvedFolder"
  Return
invalid_folder:
  ${NSD_SetText} $folderPreview "请输入完整路径，例如 D:\软件。"
FunctionEnd

Function ApplyFolder
  Call ResolveFolder
  ${If} $resolvedFolder == ""
    Abort
  ${EndIf}
  StrCpy $INSTDIR $resolvedFolder
FunctionEnd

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

!ifdef FETCH_MEDIA
  StrCpy $1 ""
  IfSilent 0 +2
  StrCpy $1 "--quiet"
  ClearErrors
  ExecWait '"$INSTDIR\${APPDIR}\prepare\PrepareMedia.exe" $1' $0
  IfErrors download_failed
  IntCmp $0 0 media_ready download_failed download_failed
download_failed:
  ; An unsuccessful upgrade must not remove the working previous version.
  ${If} $oldBuild != "${BUILD_ID}"
    StrCpy $1 $INSTDIR
    StrCpy $INSTDIR "$1\${APPDIR}"
    !include "${CLEAN_FILES}"
    RMDir "$INSTDIR"
    StrCpy $INSTDIR $1
    RMDir "$INSTDIR"
  ${EndIf}
  StrCpy $errorText "媒体组件尚未准备好。请检查网络后重新安装。"
  Goto failed
media_ready:
!endif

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
