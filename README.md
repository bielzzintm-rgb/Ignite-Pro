# Ignite Pro 7.0 (`v7.0.3.7`)

**Otimizador de desempenho e central gamer nativo para Windows 10/11 (x64, C# WPF / .NET Framework 4.8+)** — focado em fluidez real, baixa latência, telemetria honesta **sem driver de kernel**, controle reversível de todas as alterações e conformidade integral com a **LGPD (Lei nº 13.709/2018)**.

---

## Principais Recursos

- **14 Telas Dedicadas em 4 Categorias (`MONITORAMENTO`, `OTIMIZAÇÃO`, `SISTEMA & APPS`, `CONTROLE`):**
  - **Dashboard:** telemetria ao vivo de CPU (clock boost real via `% Processor Performance`), RAM (ativo + Standby Cache), GPU (VRAM global DXGI/PDH + temperatura nativa WDDM via `D3DKMTQueryAdapterInfo`, sem driver) e Rede (Download/Upload, Ping ICMP, Jitter e Perda).
  - **Modo Gamer Global (Tema Vermelho) & Perfis `.cfg`:** alterna toda a interface para o tema carmesim, ativa o plano *Ignite Máximo* (`CPMINCORES=100%`, `PERFBOOSTMODE=2`, `PROCFREQMAX=0`, PCIe ASPM e USB Suspend desligados na tomada), aplica `EcoQoS` em apps de fundo e organiza jogos por categorias com arquivos de perfil individuais e Auto-Boost reversível.
  - **Energia & CPU:** matriz ao vivo de núcleos lógicos + controles diretos `powrprof.dll` sem overclock arriscado.
  - **Memory Cleaner & Disk Optimizer:** visão proporcional de memória, multi-unidades (`C:`, `F:`, `G:`…), limpeza segura de temporários (ignorando links simbólicos) e TRIM.
  - **Drivers (WHQL):** inventário completo de drivers assinados (`Win32_PnPSignedDriver`), detecção de dispositivos com erro, busca e instalação oficial WHQL via Windows Update Agent (`Microsoft.Update.Session`), backup em 1 clique (`pnputil /export-driver`) e portais oficiais dos fabricantes detectados (AMD, NVIDIA, Intel, Realtek).
  - **Desinstalar Apps & Microsoft Edge:** aba dedicada para apps Desktop (Win32/MSI), UWP e remoção do Microsoft Edge via instalador oficial **preservando 100% o WebView2 Runtime**, com opção reversível para bloquear reinstalação.
  - **Processos, Serviços & Inicialização:** identidade composta de processos (`PID + criação + sessão`) + EcoQoS, inventário SCM completo com serviços críticos/anti-cheat protegidos e controle separado `HKCU` vs `HKLM`.
  - **Reparo do Windows (DISM, SFC, Rede & Disco):** central oficial de integridade (`DISM /CheckHealth`, `/ScanHealth`, `/RestoreHealth`, `/StartComponentCleanup`, `sfc /scannow`, `ipconfig /flushdns`, `netsh winsock/int ip reset`, `chkdsk C: /scan`, `wsreset`, `mdsched`) com Reparo Completo em 1 clique e acesso direto aos logs CBS/DISM.
  - **Scripts (`.ps1` / `.bat`):** ambiente limpo sem scripts pré-selecionados para colar, digitar ou importar arquivos PowerShell (`.ps1`) ou Batch (`.bat`), executar sob demanda (`Run`) com saída ao vivo no console integrado ou em modo elevado (UAC).
  - **Histórico (Diário Transacional v2):** gravação de intenção antes de escrever no sistema, backup `.bak`, checksum SHA-256 por linha e detecção de conflitos externos antes de desfazer.
  - **Configurações, Atualizações & Wiki:**
    - **Atualizador Seguro via GitHub:** 100% sob demanda (opt-in), TLS 1.2+, allowlist estrita de domínios GitHub e **conferência criptográfica obrigatória de `SHA256.txt`** (OWASP / D36).
    - **Meu Computador (Peças):** leitura real de CPU, GPU, módulos de RAM, Placa-Mãe/BIOS e discos com explicações em português claro.
    - **Sobre & Wiki:** enciclopédia pesquisável de todas as funções do aplicativo.

---

## Instalação & Desinstalação

Baixe a versão mais recente na aba **Releases** deste repositório:
1. Execute `IgnitePro-7.0-Preview3-Setup-x64.exe` (Windows 10/11 64-bit com .NET Framework 4.8+).
2. Escolha os componentes (atalhos, inicialização opcional na bandeja) e a pasta de instalação.
3. Nenhuma alteração é aplicada no Windows durante a instalação.
4. Para remover, utilize o **Desinstalador oficial** (Painel de Controle ou Menu Iniciar), que permite escolher se deseja manter ou apagar seus dados locais (`%LOCALAPPDATA%\IgnitePro7`).

---

## Compilação a partir do Código-Fonte

Requisitos: Windows 10/11 x64, .NET SDK (para testes e build `net48`) e NSIS 3.x Unicode (`makensis.exe`).

```powershell
cd src
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Windows.ps1
```

Isso executa os **55 testes automatizados** (`tests/Checks.csproj`), compila `IgnitePro.exe` (`Release`, x64), gera o instalador NSIS (`setup.nsi`) e calcula os hashes SHA-256.

---

## Auditorias & Privacidade (LGPD)

Toda a documentação técnica de auditoria UX/UI, arquitetura, LGPD e segurança D36 está disponível em [`UX_UI_AUDIT/`](UX_UI_AUDIT/):
- [`00_RESUMO_EXECUTIVO_E_NOTAS.md`](UX_UI_AUDIT/00_RESUMO_EXECUTIVO_E_NOTAS.md)
- [`01_PESQUISA_E_ARQUITETURA_IA.md`](UX_UI_AUDIT/01_PESQUISA_E_ARQUITETURA_IA.md)
- [`02_DESIGN_SYSTEM_E_PROPOSTAS.md`](UX_UI_AUDIT/02_DESIGN_SYSTEM_E_PROPOSTAS.md)
- [`03_PROBLEMAS_SKILLS_E_VALIDACAO.md`](UX_UI_AUDIT/03_PROBLEMAS_SKILLS_E_VALIDACAO.md)
- [`04_AUDITORIA_LGPD_E_SEGURANCA.md`](UX_UI_AUDIT/04_AUDITORIA_LGPD_E_SEGURANCA.md)

> **Aviso de Transparência:** Esta versão Preview não possui certificado digital comercial EV/OV (Authenticode). A integridade dos downloads é garantida por HTTPS TLS 1.2+, allowlist de domínios oficiais do GitHub e conferência criptográfica obrigatória de `SHA256.txt`.
