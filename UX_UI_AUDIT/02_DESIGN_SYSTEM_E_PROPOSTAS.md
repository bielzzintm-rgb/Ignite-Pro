# 02. Design System Centralizado & 3 Propostas Visuais

## 1. Tokens do Design System (`Theme.cs`)

| Token | Claro (`Light`) | Escuro (`Dark`) | Modo Gamer Global (`Gamer`) |
|---|---|---|---|
| `WindowBg` | `#F5F7FB` | `#0E121D` | `#0F0609` |
| `SidebarBg` | `#FFFFFF` | `#161C2A` | `#14080B` |
| `CardBg` | `#FFFFFF` | `#1B2233` | `#200D13` |
| `SubSurfaceBg` | `#F1F5F9` | `#21293C` | `#2B121A` |
| `Border` | `#E2E8F0` | `#2E384F` | `#471C28` |
| `TextPrimary` | `#121728` | `#F8FAFF` | `#FFF5F7` |
| `TextMuted` | `#64748B` | `#94A3BD` | `#C59AA3` |
| `Accent` | `#E11D48` | `#F43F5E` | `#FF2A4B` |
| `Violet / Secondary` | `#7C3AED` | `#8B5CF6` | `#D91636` |
| `GuideBg` | `#F6F8FB` | `#233046` | `#33141D` |

- **Tipografia:** `Segoe UI` (ClearType Display) — Display/H1 `22px Bold`, H2 `14–15px Bold`, Body `12.5px`, Caption `10.5–11.5px`, Micro-Header Sidebar `9.5px Bold Uppercase`.
- **Grid & Espaçamento:** Escala modular de 4px (`4, 6, 8, 10, 12, 14, 16, 24px`); janela padrão `1210 × 658` (`MinWidth=960, MinHeight=600`).

## 2. As Três Propostas Visuais Avaliadas (Seção 18)

| Critério | Proposta A — Evolução Conservadora | Proposta B — Modernização Modular (ESCOLHIDA ✅) | Proposta C — Direção Experimental Full-Glass |
|---|---|---|---|
| **Conceito** | Manter 7 abas + sub-abas internas, ajustando apenas margens e cores. | Preservar 100% as 3 referências oficiais no Dashboard/Gaming Mode, expandir para 4 categorias na sidebar, criar aba dedicada `Desinstalar Apps` e diversificar o layout interno de cada tela (Master-Detail, Core Matrix, Segmented Bar, Timeline). | Redesenhar todas as telas com glassmorphism translúcido, transparência Acrylic e dashboard de widget livre arrastável. |
| **Vantagens** | Risco técnico mínimo. | Resolve integralmente a reclamação de funções amontoadas e repetição visual; mantém 85–88% de fidelidade pixel às referências originais; altíssima ergonomia Fluent 2. | Visual chamativo em demos. |
| **Desvantagens** | Não resolve a sobrecarga do `Speed Booster` nem a falta de aba própria para Apps. | Exige refatoração modular das views (`OptimizationViews`, `AppsUninstallerView`, `SystemInspectorsViews`). | Quebra a fidelidade obrigatória às referências oficiais e aumenta overhead de GPU/DWM durante jogos. |
| **Decisão Objetiva** | Rejeitada (não atende IA). | **Aprovada e Implementada na Preview 3.** | Rejeitada (conflita com desempenho em jogos e referências). |
