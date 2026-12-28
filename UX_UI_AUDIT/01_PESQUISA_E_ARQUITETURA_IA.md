# 01. Pesquisa Real de Referências & Arquitetura da Informação

*Data da pesquisa real na web: 28/12/2026.*

## 1. Benchmark Competitivo (Segmento: Utilitários Desktop & Performance PC)

| Referência | Categoria | Pontos Positivos Aplicados | Pontos Negativos Evitados | Aplicabilidade ao Ignite Pro |
|---|---|---|---|---|
| **NVIDIA App** | Tuning & Biblioteca Gamer | Navegação limpa em blocos claros, sem login obrigatório, biblioteca visual de jogos com perfis 1-click. | Alto consumo de memória pelo Chrome Embedded Framework (CEF) e telemetria externa. | Inspiração para biblioteca de jogos categorizada e simplicidade de 1 clique, porém em **WPF nativo leve**. |
| **AMD Software: Adrenalin** | Telemetria & Tuning | Perfis individuais por jogo, métricas ricas de GPU/CPU/VRAM em tempo real. | Submenus profundamente aninhados atrás de engrenagens que confundem usuários intermediários. | Trazemos os perfis por jogo e temperatura WDDM sem esconder funções em submenus profundos. |
| **NZXT CAM** | Monitoramento Estético | Tipografia limpa, gráficos escuros legíveis, leitura rápida de carga/temperatura. | Consumo em segundo plano constante e coleta de telemetria proprietária. | Estética limpa de medidores e sparklines com coleta **100% local e pausada na bandeja**. |
| **Microsoft PC Manager / Fluent 2** | Design System Desktop | Sidebar categorizada à esquerda + **Master-Detail Split** (lista à esquerda, inspetor fixo à direita) para processos e apps. | Limitação para remover apps integrados (como Edge). | Base estrutural da nova sidebar em 4 grupos e das telas Master-Detail de `Processos` e `Serviços`. |
| **Win11Debloat & WinUtil (GitHub)** | Debloat & Edge Removal | Remoção segura do Microsoft Edge via `setup.exe --force-uninstall` preservando `WebView2 Runtime` + política `EdgeUpdate\InstallDefault=0`. | Execução via scripts PowerShell externos sem diário transacional ou reversão granular. | Incorporamos o método seguro oficial com **broker elevado allowlisted** e registro no Diário. |
| **Laws of UX (Fitts, Hick, Jakob) & WCAG 2.2 AA** | Ergonomia & Acessibilidade | Agrupamento por categoria reduzindo tempo de decisão (Hick), ações destrutivas separadas e confirmadas (Fitts), contraste ≥ 4,5:1 e rótulos textuais junto às cores. | Layouts genéricos de IA com cards repetitivos sem hierarquia. | Aplicado na diversificação dos 7 padrões de layout e no contraste dos 3 temas. |

## 2. Mapa de Arquitetura da Informação (Antes vs. Depois)

### Arquitetura Anterior (Preview 2 — Sobrecarregada)
```text
Sidebar (7 itens planos)
├── Dashboard
├── Speed Booster  <-- GARGALO: 6 subsistemas comprimidos em 1 aba!
│   ├── Energia
│   ├── Debloat
│   ├── Apps & Edge (escondido em sub-aba!)
│   ├── Serviços
│   ├── Processos
│   └── Histórico
├── Memory Cleaner
├── Disk Optimizer
├── Startup Manager
├── Gaming Mode (sem categorias nem perfis por arquivo)
└── Settings
```

### Nova Arquitetura Otimizada (Preview 3 — 4 Categorias, 11 Telas Dedicadas)
```text
Sidebar Categorizada (Fluent 2 / Linear — 1 clique para tudo!)
├── [MONITORAMENTO]
│   ├── Dashboard          -> 2x2 Claro / 4x1 Escuro & Gamer Global (Fidelidade originais/)
│   └── Gaming Mode        -> Central Gamer + Biblioteca Categorizada + Perfis .cfg por jogo
├── [OTIMIZAÇÃO]
│   ├── Energia & CPU      -> Split 2 Colunas: Matriz 12 Núcleos + Rack powrprof.dll
│   ├── Memory Cleaner     -> Barra Segmentada Proporcional + Top Consumidores Ranqueados
│   └── Disk Optimizer     -> Storage Bento Multi-Unidades (C:, F:, G:) + Split Limpeza/TRIM
├── [SISTEMA & APPS]
│   ├── Desinstalar Apps   -> ABA DEDICADA: Hero Microsoft Edge (WebView2 intacto) + Desktop + UWP + Debloat
│   ├── Processos          -> Master-Detail Split: Tabela Virtualizada + Inspetor Lateral EcoQoS
│   ├── Serviços           -> Master-Detail Split: 274 Serviços SCM + Inspetor Técnico Lateral
│   └── Inicialização      -> Dual-Scope Split: HKCU Editável vs HKLM Protegido
└── [CONTROLE]
    ├── Histórico          -> Linha do Tempo Transacional Vertical com Desfazer Individual
    └── Configurações      -> Miniaturas Visuais de Tema + Ping ICMP + Ferramentas Windows
```
