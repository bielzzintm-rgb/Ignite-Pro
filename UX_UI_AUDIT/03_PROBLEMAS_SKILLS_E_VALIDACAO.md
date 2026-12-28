# 03. Catálogo de Problemas (P0–P4), Status das Skills & Validação

## 1. Problemas Identificados e Resolvidos na Preview 3

| ID | Prioridade | Tela / Módulo | Problema | Solução Aplicada | Status |
|---|---|---|---|---|---|
| `UX-01` | **P1** | Navegação Global | 6 funções amontoadas dentro de `Speed Booster`; Desinstalador escondido em sub-aba. | Sidebar categorizada em 4 blocos com 11 abas de topo, incluindo aba dedicada `Desinstalar Apps`. | ✅ Resolvido |
| `UX-02` | **P1** | Modo Gamer | Tema vermelho não persistia ao navegar para `Dashboard` ou outras telas com Modo Gamer ativo. | Trava global de tema vermelho (`AppTheme.Gamer`) em todas as 11 telas enquanto `Engine.GamerModeActive == true`. | ✅ Resolvido |
| `UX-03` | **P1** | Gaming Mode | Ausência de categorias e gerenciamento de perfis individuais por jogo. | Criado `GameProfileManager.cs` com categorias customizáveis (`categories.dat`), perfis `.cfg` por jogo, auto-scanner Steam/Epic/Riot e editor inline. | ✅ Resolvido |
| `UX-04` | **P1** | Layout Geral | Repetição visual excessiva (mesmo layout de 3 cards + lista em todas as abas). | 7 layouts especializados: 2×2/4×1 Telemetry, Core Matrix Split, RAM Segmented Bar, Multi-Drive Bento, Edge Hero Catalog, Master-Detail Processos/Serviços, Dual-Scope Startup e Timeline Histórico. | ✅ Resolvido |
| `BUG-01` | **P1** | Telemetria GPU | VRAM mostrava `0,0 GB` (apenas processo local) e temperatura de GPU ausente (`N/D`). | Adicionado PDH `GPU Adapter Memory` global (`1,1 GB / 8,0 GB`) + WDDM `D3DKMTQueryAdapterInfo` nativo (`64–65 °C`). | ✅ Resolvido |
| `BUG-02` | **P1** | AppUninstaller | Escapamento de aspas duplas no PowerShell ocultava apps UWP da Loja (listando 20 em vez de 59). | Reescrita da consulta com concatenação de aspas simples — 59 apps (Desktop + UWP + Edge) listados corretamente. | ✅ Resolvido |
| `UX-05` | **P2** | Cabeçalho Dashboard | Selo de status cortava horizontalmente em janelas estreitas. | Substituído `StackPanel` rígido por `WrapPanel` responsivo. | ✅ Resolvido |
| `REL-01` | **P0** (Estável) | Distribuição | Executável e instalador sem certificado digital EV/OV comercial. | Documentado honestamente como bloqueio para publicação Estável (permanece Preview 3). | ⚠️ Pendente |
| `QA-01` | **P1** (Estável) | Multi-Ambiente | Falta execução em VM descartável limpa Win10 22H2 / Win11 + leitor de tela NVDA + 200% DPI. | Registrado em `Casos.csv` como `NOT_RUN` até validação externa em VM. | ⚠️ Pendente |

## 2. Transparência de Skills e Metodologias (Seção 22)

| Skill / Ferramenta | Status Real no Ambiente | Detalhamento |
|---|---|---|
| **Emil Kowalski Skills** | `NÃO INSTALADA — PRINCÍPIOS APLICADOS MANUALMENTE` | Aplicados princípios de feedback imediato, sem animações lentas e indicadores indeterminados reais. |
| **Design Taste Frontend** | `NÃO INSTALADA — PRINCÍPIOS APLICADOS MANUALMENTE` | Aplicado critério editorial, diversificação de layouts e eliminação de aparência genérica de IA. |
| **Impeccable** | `NÃO INSTALADA — PRINCÍPIOS APLICADOS MANUALMENTE` | Aplicada auditoria rigorosa de consistência, contraste AA e inspeção real por capturas. |
| **Ponytail / Caveman / RTK / Graphify** | `NÃO INSTALADA` | Não instaladas neste ambiente Windows; aplicadas regras equivalentes de objetividade e economia de contexto. |

## 3. Validação Executada na Preview 3 (`7.0.3.0`)
- **Compilação C# WPF x64 (`net48` Release):** `0` erros, `0` avisos.
- **Testes Automatizados (`.NET 10`):** **46 / 46 testes aprovados** (regras, broker allowlist incluindo `edge_uninstall` e `edge_block_reinstall`, Diário Transacional v2, backup `.bak`, grafo de dependências).
- **Capturas Reais Renderizadas em Windows 11:** 15 screenshots ao vivo validando todas as 11 abas em Claro, Escuro e Modo Gamer Global.
