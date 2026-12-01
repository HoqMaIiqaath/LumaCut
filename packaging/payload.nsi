!define DESCRIPTION "LumaCut application files"
!include "common.nsh"
Name "LumaCut"
Caption "LumaCut"
OutFile "${OUTFILE}"
SetCompressor /SOLID lzma
CRCCheck force
AutoCloseWindow true
ShowInstDetails nevershow
!include "MUI2.nsh"
!define MUI_ICON "${ICON}"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Section
  ; Only the release wrappers choose a destination for this internal archive.
  ${If} $INSTDIR == ""
    SetErrorLevel 1
    Quit
  ${EndIf}
  SetOutPath "$INSTDIR"
  File /r "${PAYLOAD}\*"
SectionEnd
