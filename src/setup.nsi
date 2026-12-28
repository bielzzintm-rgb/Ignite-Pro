Unicode True
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "Sections.nsh"

Name "Ignite Pro 7.0"
Caption "Ignite Pro 7.0 — Assistente de Instalação"
UninstallCaption "Ignite Pro 7.0 — Assistente de Desinstalação"
OutFile "IgnitePro-7.0-Preview3-Setup-x64.exe"
InstallDir "$PROGRAMFILES64\Ignite Pro 7"
InstallDirRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\IgnitePro7" "InstallLocation"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "Ignite Pro 7.0 • Windows x64"

; Metadados de versão no executável do instalador
VIProductVersion "7.0.3.5"
VIAddVersionKey "ProductName" "Ignite Pro 7.0"
VIAddVersionKey "CompanyName" "Ignite Pro"
VIAddVersionKey "FileDescription" "Instalador Oficial do Ignite Pro 7.0 (x64)"
VIAddVersionKey "FileVersion" "7.0.3.5"
VIAddVersionKey "ProductVersion" "7.0.3.5"
VIAddVersionKey "LegalCopyright" "Ignite Pro"

; Identidade visual alinhada à Auditoria UX/UI (Instalação & Desinstalação)
!define MUI_ICON "logo.ico"
!define MUI_UNICON "logo.ico"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "install_header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "uninstall_header.bmp"
!define MUI_WELCOMEFINISHPAGE_BITMAP "install_sidebar.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "uninstall_sidebar.bmp"
!define MUI_ABORTWARNING
!define MUI_ABORTWARNING_TEXT "Deseja cancelar a instalação do Ignite Pro 7.0? Nenhuma alteração foi feita no seu sistema."
!define MUI_UNABORTWARNING
!define MUI_UNABORTWARNING_TEXT "Deseja cancelar a desinstalação? O Ignite Pro 7.0 permanecerá instalado."

; ======================== PÁGINAS DE INSTALAÇÃO ========================
!define MUI_WELCOMEPAGE_TITLE "Bem-vindo ao Ignite Pro 7.0"
!define MUI_WELCOMEPAGE_TEXT "Este assistente instalará o Ignite Pro 7.0 (x64) no seu computador.$\r$\n$\r$\n• Nenhuma otimização é aplicada durante a instalação.$\r$\n• Telemetria 100% local, sem driver de kernel e sem envio de dados (LGPD).$\r$\n• Todas as alterações do app possuem controle reversível.$\r$\n$\r$\nClique em Avançar para escolher os componentes e o local de instalação."
!insertmacro MUI_PAGE_WELCOME

!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_PAGE_HEADER_TEXT "Escolher Componentes"
!define MUI_PAGE_HEADER_SUBTEXT "Selecione os atalhos e opções adicionais que deseja instalar."
!insertmacro MUI_PAGE_COMPONENTS

!define MUI_PAGE_HEADER_TEXT "Local de Instalação"
!define MUI_PAGE_HEADER_SUBTEXT "Escolha a pasta onde o Ignite Pro 7.0 será instalado."
!insertmacro MUI_PAGE_DIRECTORY

!define MUI_PAGE_HEADER_TEXT "Instalando o Ignite Pro 7.0"
!define MUI_PAGE_HEADER_SUBTEXT "Copiando arquivos e preparando o desinstalador seguro..."
!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Ignite Pro 7.0 instalado com sucesso"
!define MUI_FINISHPAGE_TEXT "A instalação foi concluída sem alterar nenhuma configuração do Windows.$\r$\n$\r$\nMarque a opção abaixo se quiser abrir o aplicativo agora mesmo."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Executar o Ignite Pro 7.0 agora"
!define MUI_FINISHPAGE_RUN_FUNCTION "LaunchIgniteProAsUser"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\LEIA-ME.txt"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Ler guia rápido e notas de versão (LEIA-ME.txt)"
!insertmacro MUI_PAGE_FINISH

; ======================== PÁGINAS DE DESINSTALAÇÃO ========================
!define MUI_WELCOMEPAGE_TITLE "Desinstalar o Ignite Pro 7.0"
!define MUI_WELCOMEPAGE_TEXT "Este assistente removerá o Ignite Pro 7.0 de forma limpa, segura e transparente.$\r$\n$\r$\nNa próxima etapa, você decide se deseja manter seu histórico de reversão e perfis de jogos ou apagar todos os dados locais do aplicativo (direito de eliminação — LGPD).$\r$\n$\r$\nFeche o Ignite Pro antes de avançar."
!insertmacro MUI_UNPAGE_WELCOME

!define MUI_PAGE_HEADER_TEXT "Opções de Remoção"
!define MUI_PAGE_HEADER_SUBTEXT "Escolha se deseja preservar ou eliminar os dados locais do Ignite Pro."
!insertmacro MUI_UNPAGE_COMPONENTS

!define MUI_PAGE_HEADER_TEXT "Confirmar Desinstalação"
!define MUI_PAGE_HEADER_SUBTEXT "Confira o local do aplicativo que será removido."
!insertmacro MUI_UNPAGE_CONFIRM

!define MUI_PAGE_HEADER_TEXT "Removendo o Ignite Pro 7.0"
!define MUI_PAGE_HEADER_SUBTEXT "Aguarde enquanto removemos os arquivos selecionados..."
!insertmacro MUI_UNPAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Desinstalação concluída"
!define MUI_FINISHPAGE_TEXT "O Ignite Pro 7.0 foi removido com tranquilidade do seu computador.$\r$\n$\r$\nNenhum arquivo residual ou serviço oculto foi deixado para trás. Se quiser voltar no futuro, basta baixar a versão mais recente."
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "PortugueseBR"

!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\IgnitePro7"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "O Ignite Pro 7.0 requer Windows de 64 bits (x64)."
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

; Inicia o Ignite Pro como usuário padrão (não elevado / asInvoker) via Explorer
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
  WriteRegStr HKLM "${UNKEY}" "DisplayVersion" "7.0.3.5"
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

; Descrições ao passar o mouse na tela de Componentes (Instalação)
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecCore} "Arquivos essenciais do Ignite Pro 7.0, guia rápido e desinstalador oficial (obrigatório)."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Cria um atalho rápido do Ignite Pro na sua Área de Trabalho."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartMenu} "Adiciona o Ignite Pro e o Desinstalador ao Menu Iniciar do Windows."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecTrayStartup} "Opcional (desmarcado por padrão): inicia o app minimizado na bandeja do sistema ao entrar no Windows."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ======================== SEÇÕES DE DESINSTALAÇÃO ========================
Section "un.Aplicativo Ignite Pro 7.0 e atalhos" un.SecApp
  SectionIn RO
  SetRegView 64
  SetShellVarContext all

  ClearErrors
  Delete "$INSTDIR\IgnitePro.exe"
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONEXCLAMATION "O Ignite Pro parece estar aberto. Feche o aplicativo (inclusive na bandeja do relógio) e clique em Tentar Novamente ou reinicie a desinstalação."
    Abort

  ; Remove entrada de inicialização na bandeja caso tenha sido ativada
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "IgnitePro"
  StrCmp $0 '$\"$INSTDIR\IgnitePro.exe$\" --tray' 0 +2
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "IgnitePro"

  ; Remove atalhos (pasta nova e legado)
  Delete "$DESKTOP\Ignite Pro.lnk"
  Delete "$SMPROGRAMS\Ignite Pro.lnk"
  Delete "$SMPROGRAMS\Ignite Pro\Ignite Pro.lnk"
  Delete "$SMPROGRAMS\Ignite Pro\Desinstalar Ignite Pro.lnk"
  RMDir "$SMPROGRAMS\Ignite Pro"

  ; Remove arquivos do programa
  Delete "$INSTDIR\LEIA-ME.txt"
  Delete "$INSTDIR\Desinstalar.exe"
  RMDir "$INSTDIR"

  ; Remove registro de Programas e Recursos
  DeleteRegKey HKLM "${UNKEY}"
SectionEnd

Section /o "un.Limpar dados locais, perfis e histórico (%LOCALAPPDATA%\IgnitePro7)" un.SecUserData
  RMDir /r "$LOCALAPPDATA\IgnitePro7"
SectionEnd

; Descrições ao passar o mouse na tela de Componentes (Desinstalação)
!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${un.SecApp} "Remove o executável IgnitePro.exe, atalhos, registro no Painel de Controle e entrada da bandeja."
  !insertmacro MUI_DESCRIPTION_TEXT ${un.SecUserData} "Opcional (LGPD): apaga permanentemente seu histórico de reversão (history.dat), perfis de jogos e preferências. Deixe desmarcado se quiser preservar o histórico para futuras reinstalações."
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
