Unicode True
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "Sections.nsh"

Name "Ignite Pro 7.0"
Caption "Ignite Pro 7.0 - Assistente de Instalação"
UninstallCaption "Ignite Pro 7.0 - Assistente de Desinstalação"
OutFile "IgnitePro-7.0-Preview3-Setup-x64.exe"
InstallDir "$PROGRAMFILES64\Ignite Pro 7"
InstallDirRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\IgnitePro7" "InstallLocation"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "Ignite Pro 7.0 (Windows 64 bits)"

; Metadados de versão no executável do instalador
VIProductVersion "7.0.3.9"
VIAddVersionKey "ProductName" "Ignite Pro 7.0"
VIAddVersionKey "CompanyName" "Ignite Pro"
VIAddVersionKey "FileDescription" "Instalador Oficial do Ignite Pro 7.0 (64 bits)"
VIAddVersionKey "FileVersion" "7.0.3.9"
VIAddVersionKey "ProductVersion" "7.0.3.9"
VIAddVersionKey "LegalCopyright" "Ignite Pro"

; Identidade visual alinhada ao Ignite Pro (Instalação e Desinstalação)
!define MUI_ICON "logo.ico"
!define MUI_UNICON "logo.ico"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "install_header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "uninstall_header.bmp"
!define MUI_WELCOMEFINISHPAGE_BITMAP "install_sidebar.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "uninstall_sidebar.bmp"
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_ABORTWARNING
!define MUI_ABORTWARNING_TEXT "Deseja cancelar a instalação do Ignite Pro 7.0? Nenhuma alteração foi feita no seu computador."
!define MUI_UNABORTWARNING
!define MUI_UNABORTWARNING_TEXT "Deseja cancelar a desinstalação? O Ignite Pro 7.0 continuará instalado normalmente."

; ======================== PÁGINAS DE INSTALAÇÃO ========================
!define MUI_WELCOMEPAGE_TITLE "Bem-vindo ao Ignite Pro 7.0"
!define MUI_WELCOMEPAGE_TEXT "Este assistente vai instalar o Ignite Pro 7.0 no seu computador de forma simples e transparente.$\r$\n$\r$\n- Nenhuma configuração do Windows é alterada durante a instalação.$\r$\n- Não instala programas extras, propagandas ou drivers invasivos.$\r$\n- Funciona 100% offline por padrão, sem coleta de dados pessoais (LGPD).$\r$\n- Todas as otimizações do aplicativo podem ser desfeitas depois.$\r$\n$\r$\nClique em Próximo para escolher os atalhos e a pasta de instalação."
!insertmacro MUI_PAGE_WELCOME

!define MUI_PAGE_HEADER_TEXT "Escolher Componentes"
!define MUI_PAGE_HEADER_SUBTEXT "Selecione os atalhos e opções que deseja incluir na instalação."
!insertmacro MUI_PAGE_COMPONENTS

!define MUI_PAGE_HEADER_TEXT "Local de Instalação"
!define MUI_PAGE_HEADER_SUBTEXT "Escolha a pasta onde o Ignite Pro 7.0 será instalado."
!insertmacro MUI_PAGE_DIRECTORY

!define MUI_PAGE_HEADER_TEXT "Instalando o Ignite Pro 7.0"
!define MUI_PAGE_HEADER_SUBTEXT "Copiando os arquivos do aplicativo e preparando o desinstalador..."
!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Ignite Pro 7.0 instalado com sucesso"
!define MUI_FINISHPAGE_TEXT "A instalação terminou com segurança e nenhuma configuração do seu Windows foi alterada.$\r$\n$\r$\nDeixe a opção abaixo marcada se quiser abrir o aplicativo agora."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Abrir o Ignite Pro 7.0 agora"
!define MUI_FINISHPAGE_RUN_FUNCTION "LaunchIgniteProAsUser"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\LEIA-ME.txt"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Abrir guia rápido de uso (LEIA-ME.txt)"
!insertmacro MUI_PAGE_FINISH

; ======================== PÁGINAS DE DESINSTALAÇÃO ========================
!define MUI_WELCOMEPAGE_TITLE "Desinstalar o Ignite Pro 7.0"
!define MUI_WELCOMEPAGE_TEXT "Este assistente vai remover o Ignite Pro 7.0 do seu computador de forma limpa e tranquila.$\r$\n$\r$\nNa próxima tela, você escolhe se quer manter ou apagar suas configurações locais e o histórico de alterações (LGPD).$\r$\n$\r$\nFeche o Ignite Pro antes de continuar."
!insertmacro MUI_UNPAGE_WELCOME

!define MUI_PAGE_HEADER_TEXT "Opções de Remoção"
!define MUI_PAGE_HEADER_SUBTEXT "Escolha se deseja manter ou apagar as preferências locais do aplicativo."
!insertmacro MUI_UNPAGE_COMPONENTS

!define MUI_PAGE_HEADER_TEXT "Confirmar Desinstalação"
!define MUI_PAGE_HEADER_SUBTEXT "Confira abaixo a pasta do programa que será removida."
!insertmacro MUI_UNPAGE_CONFIRM

!define MUI_PAGE_HEADER_TEXT "Removendo o Ignite Pro 7.0"
!define MUI_PAGE_HEADER_SUBTEXT "Aguarde enquanto removemos os arquivos selecionados..."
!insertmacro MUI_UNPAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Desinstalação concluída"
!define MUI_FINISHPAGE_TEXT "O Ignite Pro 7.0 foi removido com segurança do seu computador.$\r$\n$\r$\nNenhum serviço oculto ou arquivo extra foi deixado para trás."
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "PortugueseBR"

!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\IgnitePro7"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "O Ignite Pro 7.0 requer Windows de 64 bits."
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "O Ignite Pro 7.0 requer Windows 10 ou Windows 11."
    Abort
  ${EndIf}
  SetRegView 64
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" Release
  ${If} $0 < 528040
    MessageBox MB_OK|MB_ICONEXCLAMATION "Instale o .NET Framework 4.8 ou superior pelo Windows Update antes de continuar."
    Abort
  ${EndIf}
FunctionEnd

; Inicia o Ignite Pro como usuário padrão (não elevado) via Explorer
Function LaunchIgniteProAsUser
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\IgnitePro.exe"'
FunctionEnd

; ======================== SEÇÕES DE INSTALAÇÃO ========================
Section "Ignite Pro 7.0 (Aplicativo principal)" SecCore
  SectionIn RO
  SetShellVarContext all
  SetRegView 64
  SetOutPath "$INSTDIR"

  File "IgnitePro.exe"
  File "LEIA-ME.txt"
  WriteUninstaller "$INSTDIR\Desinstalar.exe"

  WriteRegStr HKLM "${UNKEY}" "DisplayName" "Ignite Pro 7.0"
  WriteRegStr HKLM "${UNKEY}" "DisplayVersion" "7.0.3.9"
  WriteRegStr HKLM "${UNKEY}" "Publisher" "Ignite Pro"
  WriteRegStr HKLM "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNKEY}" "DisplayIcon" "$INSTDIR\IgnitePro.exe"
  WriteRegStr HKLM "${UNKEY}" "UninstallString" '$\"$INSTDIR\Desinstalar.exe$\"'
  WriteRegStr HKLM "${UNKEY}" "QuietUninstallString" '$\"$INSTDIR\Desinstalar.exe$\" /S'
  WriteRegDWORD HKLM "${UNKEY}" "EstimatedSize" 1024
  WriteRegDWORD HKLM "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNKEY}" "NoRepair" 1
SectionEnd

Section "Atalho na Área de Trabalho" SecDesktop
  SetShellVarContext all
  CreateShortcut "$DESKTOP\Ignite Pro.lnk" "$INSTDIR\IgnitePro.exe" "" "$INSTDIR\IgnitePro.exe" 0
SectionEnd

Section "Atalho no Menu Iniciar" SecStartMenu
  SetShellVarContext all
  CreateDirectory "$SMPROGRAMS\Ignite Pro"
  CreateShortcut "$SMPROGRAMS\Ignite Pro\Ignite Pro.lnk" "$INSTDIR\IgnitePro.exe" "" "$INSTDIR\IgnitePro.exe" 0
  CreateShortcut "$SMPROGRAMS\Ignite Pro\Desinstalar Ignite Pro.lnk" "$INSTDIR\Desinstalar.exe" "" "$INSTDIR\Desinstalar.exe" 0
SectionEnd

Section /o "Iniciar minimizado na bandeja com o Windows" SecTrayStartup
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "IgnitePro" '$\"$INSTDIR\IgnitePro.exe$\" --tray'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecCore} "Arquivos principais do Ignite Pro 7.0, guia rápido e desinstalador oficial (obrigatório)."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Cria um atalho do Ignite Pro na sua Área de Trabalho."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartMenu} "Adiciona o Ignite Pro e o Desinstalador ao Menu Iniciar do Windows."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecTrayStartup} "Opcional (desmarcado por padrão): inicia o programa minimizado perto do relógio ao ligar o Windows."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ======================== SEÇÕES DE DESINSTALAÇÃO ========================
Section "un.Aplicativo Ignite Pro 7.0 e atalhos" un.SecApp
  SectionIn RO
  SetRegView 64
  SetShellVarContext all

  ClearErrors
  Delete "$INSTDIR\IgnitePro.exe"
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONEXCLAMATION "O Ignite Pro parece estar aberto. Feche o aplicativo (inclusive perto do relógio) e tente novamente."
    Abort

  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "IgnitePro"
  StrCmp $0 '$\"$INSTDIR\IgnitePro.exe$\" --tray' 0 +2
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "IgnitePro"

  Delete "$DESKTOP\Ignite Pro.lnk"
  Delete "$SMPROGRAMS\Ignite Pro.lnk"
  Delete "$SMPROGRAMS\Ignite Pro\Ignite Pro.lnk"
  Delete "$SMPROGRAMS\Ignite Pro\Desinstalar Ignite Pro.lnk"
  RMDir "$SMPROGRAMS\Ignite Pro"

  Delete "$INSTDIR\LEIA-ME.txt"
  Delete "$INSTDIR\Desinstalar.exe"
  RMDir "$INSTDIR"

  DeleteRegKey HKLM "${UNKEY}"
SectionEnd

Section /o "un.Apagar configurações locais, perfis e histórico" un.SecUserData
  RMDir /r "$LOCALAPPDATA\IgnitePro7"
SectionEnd

!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${un.SecApp} "Remove o programa Ignite Pro 7.0, os atalhos e a entrada em Programas e Recursos."
  !insertmacro MUI_DESCRIPTION_TEXT ${un.SecUserData} "Opcional (LGPD): apaga permanentemente seu histórico de alterações, perfis de jogos e preferências salvas localmente."
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END