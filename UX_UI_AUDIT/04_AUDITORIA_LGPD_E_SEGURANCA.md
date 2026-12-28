# Auditoria de Conformidade LGPD, Segurança de Dados e Atualizador GitHub (Ignite Pro 7.0.3.1)

**Data:** 2026-12-28  
**Escopo:** Instalador/Desinstalador NSIS 3.11 (`setup.nsi`), Atualizador via GitHub Releases (`UpdateService.cs`), Inventário de Hardware (`HardwareInventory.cs`), Diário Transacional v2 (`Journal.cs`) e arquitetura de privilégio mínimo (`Engine.cs`).

---

## 1. Conformidade com a LGPD (Lei nº 13.709/2018)

O Ignite Pro foi projetado sob os princípios de **Privacy by Design** e **Privacy by Default** (Art. 46 e Art. 49 da LGPD). Por padrão, o aplicativo opera **100% offline** e não coleta, armazena em nuvem, compartilha ou monetiza nenhum dado pessoal ou identificador do computador.

| Princípio / Artigo LGPD | Como o Ignite Pro 7.0.3.1 Atende | Evidência no Código |
|---|---|---|
| **Finalidade e Necessidade** (Art. 6º, I e III) | Coleta apenas leituras locais voláteis (CPU, RAM, GPU, discos, rede) para exibir em tela ao próprio usuário. Nada é transmitido para terceiros. | `TelemetryEngine.cs`, `HardwareInventory.cs` |
| **Zero Telemetria / Privacy by Default** (Art. 49) | Nenhuma requisição HTTP em segundo plano, nenhum analytics, nenhum crash reporter automático. A consulta ao GitHub ocorre **somente** após clique explícito do usuário. | `UpdateService.cs` (`CheckLatestReleaseAsync` apenas no botão) |
| **Minimização de Metadados de Rede** (Art. 6º, III) | Ao consultar o GitHub sob demanda, o cabeçalho `User-Agent` é estritamente genérico (`IgnitePro-Updater/7.0`), sem nome de usuário, hostname, SID, GUID de máquina, serial de hardware ou lista de apps instalados. | `UpdateService.CreateClient()` |
| **Transparência e Livre Acesso** (Art. 6º, IV e VI; Art. 18, II) | Todos os arquivos salvos localmente ficam concentrados em uma única pasta visível (`%LOCALAPPDATA%\IgnitePro7`) com botão direto **Abrir Pasta de Dados** em `Configurações > Atualizações & LGPD`. | `SystemInspectorsViews.cs`, `Journal.cs` |
| **Direito de Eliminação** (Art. 18, VI) | O desinstalador guiado exibe a opção explícita (desmarcada por padrão para evitar perda acidental do histórico de reversão) **"Limpar dados locais, perfis e histórico (`%LOCALAPPDATA%\IgnitePro7`)"**, permitindo apagar 100% dos registros locais em um clique. | `setup.nsi` (`un.SecUserData`) |
| **Segurança e Integridade** (Art. 46) | Diário transacional protegido por checksum SHA-256 por linha, escrita atômica com backup `.bak` e vínculo de identidade local para evitar reversões indevidas. | `Journal.cs` |

---

## 2. Auditoria de Segurança do Atualizador GitHub (OWASP & Caso D36)

| Vetor de Ameaça | Controle Implementado | Status / Teste Automatizado |
|---|---|---|
| **Interceptação MITM / Downgrade HTTP** | Exige HTTPS estrito com **TLS 1.2+** (`SecurityProtocolType.Tls12` / TLS 1.3 nativo do SO). URLs `http://` são rejeitadas antes da conexão. | **APROVADO** (`D36: HTTP inseguro bloqueado`) |
| **Redirecionamento Malicioso / SSRF / Spoofing de Domínio** | Allowlist fechada de 4 hosts oficiais do GitHub (`api.github.com`, `github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com`), validada na URL inicial **e** na URI final após redirecionamentos. | **APROVADO** (`D36: Domínios externos/spoofed bloqueados`) |
| **Injeção de Caminho / Slug Malicioso** | Validação estrita por expressão regular `^[A-Za-z0-9_.\-]+/[A-Za-z0-9_.\-]+$` no repositório GitHub configurado. | **APROVADO** (`D36: Path traversal/injeção rejeitado`) |
| **Pacote Adulterado / Supply-Chain Tampering (D36)** | Exige o manifesto `SHA256.txt` publicado na mesma Release. Antes de oferecer a execução do instalador, calcula o SHA-256 real do `.exe` baixado; qualquer divergência **descarta imediatamente o arquivo temporário** e mantém intacta a instalação atual. | **APROVADO** (`D36: Verificação SHA-256 rejeita pacote adulterado`) |
| **Ataque de Downgrade de Versão** | Comparação semântica (`ParseSemVer` / `IsNewerVersion`) impede oferecer versões iguais ou inferiores à instalada (`7.0.3.1`). | **APROVADO** (`Updater: Impede downgrade`) |
| **Execução Elevada Indevida** | O instalador exige confirmação explícita do usuário antes de ser iniciado; após instalar, o checkbox *"Executar o Ignite Pro 7.0 agora"* inicia o app via `explorer.exe` como usuário padrão (`asInvoker`), jamais elevado. | **APROVADO** (`setup.nsi`: `LaunchIgniteProAsUser`) |

> **Nota Honesta sobre Assinatura Digital (EV/OV):** Esta compilação Preview 3.1 não possui certificado digital Authenticode comercial (EV/OV). Por isso, o Windows SmartScreen pode exibir aviso de editor desconhecido na primeira execução, e a validação de integridade da atualização é garantida via **TLS 1.2+ + Allowlist GitHub + SHA-256 obrigatório**.

---

## 3. Como Publicar Novas Versões no GitHub para o Botão de Atualização Funcionar

Para que o botão **Verificar Atualizações no GitHub** dentro de `Configurações > Atualizações & LGPD` baixe e valide futuras versões automaticamente:

1. O canal oficial de atualizações é configurado internamente sem expor endereços pessoais ou links na interface do usuário.
2. Crie uma **Release** com tag semântica maior que a atual (ex.: `v7.0.4.0`).
3. Anexe na Release exatamente dois arquivos (Assets):
   - O instalador com `Setup` no nome (ex.: `IgnitePro-7.0.4-Setup-x64.exe`).
   - O arquivo `SHA256.txt` no formato padrão (`<64-hex-sha256>  IgnitePro-7.0.4-Setup-x64.exe`).
4. Pronto: ao clicar em **Verificar Atualizações no GitHub**, o Ignite Pro detecta a nova versão, exibe as notas da Release, baixa o instalador, confere o SHA-256 automaticamente e só então solicita confirmação para instalar.

---

## 4. Auditoria UX/UI do Instalador e Desinstalador (`setup.nsi`)

### Instalador (5 Etapas Guiadas — Identidade Visual Carmesim/Violeta)
1. **Boas-vindas (`install_sidebar.bmp` 164×314):** Apresenta de forma transparente que nada é alterado no sistema durante a instalação e que há zero telemetria externa.
2. **Escolher Componentes (`install_header.bmp` 150×57):**
   - `Ignite Pro 7.0 (Aplicativo principal)` — obrigatório.
   - `Atalho na Área de Trabalho` — marcado por padrão.
   - `Atalho no Menu Iniciar` — marcado por padrão (inclui atalho de Desinstalação).
   - `Iniciar minimizado na bandeja com o Windows` — **opt-in** (desmarcado por padrão, evitando persistência indesejada).
3. **Local de Instalação:** Pasta personalizável (padrão `C:\Program Files\Ignite Pro 7`).
4. **Progresso:** Instalação limpa com compressor LZMA sólido (~257 KB).
5. **Conclusão:** Opção **"Executar o Ignite Pro 7.0 agora"** (via `LaunchIgniteProAsUser`, preservando privilégio mínimo `asInvoker`) + opção secundária *"Ler guia rápido (LEIA-ME.txt)"*.

### Desinstalador Tranquilo (5 Etapas Espelhadas — Identidade Visual Azul-Ardósia)
1. **Boas-vindas (`uninstall_sidebar.bmp` 164×314):** Tom calmo e acolhedor, sem dark patterns ou retenção forçada.
2. **Opções de Remoção (`uninstall_header.bmp` 150×57):**
   - `Aplicativo Ignite Pro 7.0 e atalhos` — obrigatório (verifica se o executável está fechado antes de prosseguir).
   - `Limpar dados locais, perfis e histórico (%LOCALAPPDATA%\IgnitePro7)` — **desmarcado por padrão** para proteger o histórico de reversão; se marcado, cumpre o direito de eliminação integral (LGPD).
3. **Confirmação:** Exibe claramente a pasta alvo.
4. **Progresso:** Remoção limpa de arquivos, atalhos, chave `Run` (se criada) e registro em Programas e Recursos.
5. **Conclusão:** Mensagem tranquila confirmando remoção sem arquivos residuais nem serviços ocultos.
