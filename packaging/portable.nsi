!define DESCRIPTION "LumaCut portable"
!include "common.nsh"
Name "LumaCut Portable"
OutFile "${OUTFILE}"
SetCompress off
CRCCheck off
SilentInstall silent
AutoCloseWindow true

Var cache
Var stage
Var callerDir
Var arguments

Section
  ${GetParameters} $arguments
  System::Call 'kernel32::GetCurrentDirectoryW(i ${NSIS_MAX_STRLEN}, w .r0)'
  StrCpy $callerDir $0
  StrCpy $cache "$LOCALAPPDATA\LumaCut\PortableCache\${BUILD_ID}"
  IfFileExists "$cache\LumaCut.exe" launch

  ; The directory becomes visible to other launchers only after a complete extraction.
  ; Every concurrent launch owns its staging directory, including its cleanup.
  CreateDirectory "$LOCALAPPDATA\LumaCut\PortableCache"
  ClearErrors
  GetTempFileName $stage "$LOCALAPPDATA\LumaCut\PortableCache"
  IfErrors failed
  Delete "$stage"
  CreateDirectory "$stage"
  IfErrors failed
  !insertmacro EmbedArchive
  ClearErrors
  ExecWait '"$PLUGINSDIR\payload.exe" /D=$stage' $0
  IfErrors incomplete
  IntCmp $0 0 0 incomplete incomplete
  IfFileExists "$stage\LumaCut.exe" 0 incomplete
  ClearErrors
  Rename "$stage" "$cache"
  IfErrors 0 launch
  Call RemoveStage
  IfFileExists "$cache\LumaCut.exe" launch failed

incomplete:
  Call RemoveStage
failed:
  MessageBox MB_ICONSTOP "无法展开 LumaCut。请检查系统盘可用空间；如果下载不完整，请重新下载便携版。"
  SetErrorLevel 1
  Quit

launch:
!ifdef FETCH_MEDIA
  IfFileExists "$cache\runtime\.ready" ready
  ClearErrors
  ExecWait '"$cache\prepare\PrepareMedia.exe"' $0
  IfErrors media_failed
  IntCmp $0 0 ready media_failed media_failed
media_failed:
  SetErrorLevel 1
  Quit
ready:
!endif
  System::Call 'kernel32::SetEnvironmentVariableW(w "LUMACUT_PORTABLE_HOME", w "$EXEDIR") i .r0'
  SetOutPath "$callerDir"
  ClearErrors
  Exec '"$cache\LumaCut.exe" $arguments'
  IfErrors 0 done
  MessageBox MB_ICONSTOP "无法启动 LumaCut。请关闭程序，移除下面的程序缓存后重试：$\r$\n$cache"
  SetErrorLevel 1
done:
SectionEnd

Function RemoveStage
  StrCpy $INSTDIR $stage
  !include "${CLEAN_FILES}"
  RMDir "$stage"
FunctionEnd
