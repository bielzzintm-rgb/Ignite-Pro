# Auditoria UX/UI de Iconografia Semântica e Diferenciação de Botões — Ignite Pro 7.0 (`v7.0.4.0`)

**Data:** 2026-12-28  
**Escopo:** Revisão completa das 14 telas dedicadas, biblioteca `VectorIcons.cs` (43 ícones vetoriais exclusivos), barra lateral e hierarquia semântica de botões primários e secundários.

---

## 1. Diagnóstico (Antes da `v7.0.4.0`)

A inspeção completa da base de código (`12.378` linhas) revelou 3 problemas de reconhecimento visual (Heurística #2 de Nielsen — *Correspondência entre o sistema e o mundo real* e #6 — *Reconhecimento em vez de memorização*):

1. **Colisões de ícones na barra lateral:** `Serviços` e `Configurações` usavam exatamente a mesma engrenagem (`settings`); `Drivers (WHQL)` repetia o ícone de `CPU`; `Desinstalar Apps` repetia a vassoura (`broom`) usada em limpezas de RAM/Disco.
2. **Ícones desconectados nos botões de ação:** botões de recarga (*Atualizar Inventário*, *Atualizar Leitura*, *Reconsultar SCM*) usavam vassoura/engrenagem/lista; *Executar (Run)* e *Jogar* usavam terminal/chama em vez de **Play (`▶`)**; *Desinstalar* usava vassoura em vez de **Lixeira (`trash`)**; *Atualizar* usava foguete/estrela em vez de **Download (`download`)**.
3. **Botões secundários indiferenciados:** todas as ações secundárias (`Desinstalar`, `Salvar`, `Inserir Arquivo`, `Backup de Drivers`, `Parar`, `Limpar`) tinham o mesmo retângulo cinza só com texto, sem ícone nem diferenciação visual de risco ou propósito.

---

## 2. Mapa Semântico Oficial (14 Abas — ZERO Colisões)

| Grupo | Aba | Ícone Exclusivo (`VectorIcons.cs`) | Significado Visual |
|---|---|---|---|
| **MONITORAMENTO** | Dashboard | `dashboard` | Grade 2×2 de painéis |
| **MONITORAMENTO** | Gaming Mode | `gamepad` | Controle de videogame |
| **OTIMIZAÇÃO** | Energia & CPU | `startup` | Raio de energia/performance |
| **OTIMIZAÇÃO** | Memory Cleaner | `ram` | Pente de memória RAM |
| **OTIMIZAÇÃO** | Disk Optimizer | `disk` | Unidade SSD/HDD |
| **SISTEMA & APPS** | Drivers (WHQL) | `driver` *(novo)* | Chip/placa de circuito com pinos |
| **SISTEMA & APPS** | Desinstalar Apps | `apps` *(novo)* | Grade de aplicativos com remoção |
| **SISTEMA & APPS** | Processos | `processes` | Linhas de lista de tarefas |
| **SISTEMA & APPS** | Serviços | `services` *(novo)* | Nós/camadas de serviço do sistema |
| **SISTEMA & APPS** | Inicialização | `rocket` | Foguete de inicialização |
| **CONTROLE** | Reparo do Windows | `wrench` | Chave inglesa de manutenção |
| **CONTROLE** | Scripts (.ps1/.bat) | `terminal` | Janela de terminal `>_` |
| **CONTROLE** | Histórico | `history` | Relógio reverso de desfazer |
| **CONTROLE** | Configurações | `settings` | Engrenagem exclusiva |

---

## 3. Sistema de Variantes de Botões & Iconografia de Ações

O método `MakeSecondaryButton` em `MainWindow.cs` foi evoluído para suportar **ícones vetoriais integrados + 4 variantes visuais semânticas** (com contraste WCAG AA nos temas Claro, Escuro e Gamer):

| Variante | Visual | Uso Padronizado | Ícones Associados |
|---|---|---|---|
| **Primary (Gradiente)** | Carmesim → Violeta + brilho sutil | Ação principal única da tela | `play`, `download`, `shield`, `refresh`, `trash`, `sparkle` |
| **Danger (Destrutivo)** | Contorno/fundo carmesim suave + ícone rosa/vermelho | Remoção, parada e limpeza | `trash` (Desinstalar/Limpar), `stop` (Parar) |
| **Accent (Destaque)** | Contorno na cor de destaque + ícone acentuado | Importação, backup, diagnóstico e logs | `folder` (Inserir Arquivo), `backup` (Backup pnputil), `doc` (Logs CBS/DISM), `search` (Escanear Jogos) |
| **Success (Confirmação)** | Contorno/fundo esmeralda suave + ícone verde | Salvamento e persistência segura | `save` (Salvar Script / Salvar Perfil) |
| **Default (Neutro)** | Superfície neutra + ícone discreto | Ferramentas auxiliares e links externos | `copy`, `refresh`, `external`, `driver`, `book`, `shield` |
