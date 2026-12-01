Unicode true
ManifestDPIAware true
RequestExecutionLevel user
Icon "${ICON}"
BrandingText "LumaCut"
VIProductVersion "${FILE_VERSION}"
VIAddVersionKey "ProductName" "LumaCut"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "${DESCRIPTION}"
VIAddVersionKey "LegalCopyright" "LumaCut Contributors"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

; The shared archive checks its own CRC before extracting any program files.
; The outer portable launcher can then take the warm path without reading the archive.
!macro EmbedArchive
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "/oname=payload.exe" "${ARCHIVE}"
!macroend
