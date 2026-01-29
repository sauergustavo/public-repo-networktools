# truth.md — Fonte Única de Verdade do Projeto Zapdos v1

> **Versão:** 2.2.0
> **Data de Criação:** 2026-01-21
> **Última Atualização:** 2026-01-22
> **Status:** Documento Oficial — MVP

---

## 1. Visão Geral do Projeto

### 1.1 Finalidade

O Zapdos v1 é um software de monitoramento de tráfego multicast para dados de mercado financeiro. Sua função é receber pacotes UDP multicast de exchanges configuráveis, coletar métricas de recepção em tempo real e apresentá-las em uma interface gráfica.

### 1.2 Público-Alvo Técnico

- Engenheiros de infraestrutura de mercado financeiro
- Equipes de suporte e operações de trading
- Desenvolvedores de sistemas de market data

### 1.3 Fluxo de Funcionamento

```
[UI Layer] → [Config/Exchange Layer] → [Runtime/Networking Layer] → [Metrics Layer] → [UI Layer]
```

| Etapa | Descrição |
|-------|-----------|
| **UI Layer** | Usuário seleciona exchange, canais, flows e NIC |
| **Config/Exchange Layer** | Carrega arquivo YAML da exchange selecionada e expõe configuração estruturada |
| **Runtime/Networking Layer** | Instancia sockets multicast conforme configuração e captura pacotes |
| **Metrics Layer** | Agrega métricas por flow em memória |
| **UI Layer** | Exibe métricas atualizadas via polling por timer |

---

## 2. Stack Tecnológico

> ⚠️ **REGRA IMUTÁVEL:** A stack abaixo não pode ser alterada durante o MVP sem revisão e atualização explícita deste documento.

| Componente | Decisão | Justificativa |
|------------|---------|---------------|
| **Linguagem** | C# 12 | Suporte nativo a sockets, async/await, alto desempenho |
| **Framework** | .NET 8 (LTS) | Suporte a single-file, AOT-ready, maturidade |
| **Sistema Operacional** | Windows 10/11 (x64) | Ambiente de produção do público-alvo |
| **Interface Gráfica** | WPF (.NET 8) | UI nativa Windows, data binding, MVVM |
| **Modelo de Concorrência** | async/await com Tasks | I/O não-bloqueante, cancelamento cooperativo |
| **Protocolo de Rede** | UDP Multicast (IPv4) | Protocolo padrão de market data |

### 2.1 Restrições de Stack

- **Não utilizar:** Blazor, MAUI, Avalonia, Windows Forms, ou qualquer outro framework de UI
- **Não utilizar:** bibliotecas de terceiros para sockets (ex: NetMQ, SuperSocket)
- **Não utilizar:** banco de dados ou persistência externa no MVP
- **Não utilizar:** dependências externas desnecessárias

### 2.2 Build e Distribuição

| Aspecto | Especificação |
|---------|---------------|
| **Prioridade** | Single-file, self-contained |
| **Alternativa** | Framework-dependent como opção |
| **Otimização** | Menor tamanho final do .exe |
| **Formato** | `.exe` Windows x64 |
| **AOT** | Opcional (não obrigatório no MVP) |

---

## 3. Arquitetura Geral do Software

### 3.1 Diagrama de Módulos

```
┌─────────────────────────────────────────────────────────────┐
│                        UI Layer                             │
│   (WPF Views, ViewModels, Commands)                        │
└─────────────────────────┬───────────────────────────────────┘
                          │ IConfigService, IRuntimeService
                          ▼
┌─────────────────────────────────────────────────────────────┐
│                  Config/Exchange Layer                      │
│   (YAML Parser, Exchange Models, Validation)               │
└─────────────────────────┬───────────────────────────────────┘
                          │ ExchangeConfig
                          ▼
┌─────────────────────────────────────────────────────────────┐
│                 Runtime/Networking Layer                    │
│   (SocketManager, MulticastListener, CancellationToken)    │
└─────────────────────────┬───────────────────────────────────┘
                          │ RawPacketData
                          ▼
┌─────────────────────────────────────────────────────────────┐
│                     Metrics Layer                           │
│   (MetricsAggregator, FlowMetrics, In-Memory Storage)      │
└─────────────────────────────────────────────────────────────┘
```

### 3.2 Responsabilidades por Módulo

#### 3.2.1 UI Layer

| PODE | NÃO PODE |
|------|----------|
| Exibir lista de exchanges disponíveis | Acessar sockets diretamente |
| Exibir canais da exchange selecionada | Parsear arquivos YAML |
| Permitir seleção de NIC | Processar pacotes de rede |
| Invocar Start/Stop do runtime | Calcular métricas |
| Exibir métricas via timer polling | Atualizar UI por evento de pacote |
| Validar entrada do usuário | Armazenar estado de configuração |

#### 3.2.2 Config/Exchange Layer

| PODE | NÃO PODE |
|------|----------|
| Carregar arquivos YAML de exchanges | Instanciar sockets |
| Validar estrutura do YAML | Gerenciar ciclo de vida do runtime |
| Expor modelo tipado de configuração | Acessar UI diretamente |
| Listar exchanges disponíveis | Calcular métricas |
| Fornecer canais e flows por exchange | Persistir dados |

#### 3.2.3 Runtime/Networking Layer

| PODE | NÃO PODE |
|------|----------|
| Criar sockets UDP multicast | Interpretar conteúdo semântico dos pacotes |
| Fazer bind em NIC específica | Acessar UI diretamente |
| Receber pacotes em loop assíncrono | Carregar configurações |
| Repassar bytes brutos para Metrics Layer | Persistir pacotes |
| Respeitar CancellationToken para encerramento | Assumir formato de mensagem |
| Gerenciar até 16 canais simultâneos | Executar com privilégios administrativos |
| Reutilizar sockets por (NIC, porta) | Criar sockets desnecessários |

#### 3.2.4 Metrics Layer

| PODE | NÃO PODE |
|------|----------|
| Receber notificação de pacote recebido | Acessar sockets |
| Calcular bytes/segundo por flow | Acessar UI diretamente |
| Calcular pacotes/segundo por flow | Persistir métricas em disco |
| Registrar timestamp de último pacote | Interpretar conteúdo do pacote |
| Expor métricas via interface para UI | Gerenciar ciclo de vida do runtime |
| Congelar métricas ao parar | Resetar métricas automaticamente |

### 3.3 Contratos de Comunicação entre Módulos

#### UI → Config

```csharp
interface IConfigService
{
    IReadOnlyList<string> GetAvailableExchanges();
    ExchangeConfig LoadExchange(string exchangeName);
}
```

#### UI → Runtime

```csharp
interface IRuntimeService
{
    Task StartAsync(IEnumerable<FlowSpec> flows, CancellationToken ct);
    Task StopAsync();
    bool IsRunning { get; }
}
```

#### UI → Metrics

```csharp
interface IMetricsService
{
    IReadOnlyList<FlowMetricsSnapshot> GetAllSnapshots();
}
```

#### Runtime → Metrics

```csharp
interface IMetricsCollector
{
    void RecordPacket(FlowKey key, int byteCount, DateTimeOffset timestamp);
}
```

---

## 4. Definição Formal de "Exchange"

> **REGRA OFICIAL:** Uma exchange é representada por um arquivo YAML individual.

### 4.1 Convenções

| Aspecto | Regra |
|---------|-------|
| **Formato de arquivo** | YAML (.yaml) |
| **Nome da exchange** | Nome do arquivo sem extensão |
| **Localização** | Pasta `exchanges/` adjacente ao executável |
| **Codificação** | UTF-8 sem BOM |

### 4.2 Escopo do MVP

O MVP considera **exclusivamente** exchanges no modelo B3 simplificado (sem Feed A/B).

Exchanges com estruturas diferentes (CME, Eurex, etc.) estão fora do escopo do MVP e exigirão extensões futuras.

---

## 5. Template Oficial de Exchange (MVP)

### 5.1 Estrutura do YAML

```yaml
exchange: <nome_da_exchange>
channels:
  "Canal 1":
    Incremental:
      multicast_ip: <ipv4>
      port: <int>
    Instrument:
      multicast_ip: <ipv4>
      port: <int>
    MarketRecovery:
      multicast_ip: <ipv4>
      port: <int>
  "Canal 2":
    ...
  "Canal N":
    ...
```

### 5.2 Exemplo Completo (B3-BMF-A)

```yaml
exchange: B3-BMF-A
channels:
  "Canal 1":
    Incremental:
      multicast_ip: 239.x.x.x
      port: 1234
    Instrument:
      multicast_ip: 239.x.x.x
      port: 1235
    MarketRecovery:
      multicast_ip: 239.x.x.x
      port: 1236
  "Canal 2":
    ...
  "Canal 10":
    ...
```

### 5.3 Campos Obrigatórios

| Campo | Tipo | Descrição |
|-------|------|-----------|
| `exchange` | string | Nome identificador da exchange |
| `channels` | object | Mapa de canais (chave: "Canal N") |
| `Incremental` | object | Fluxo de dados incrementais |
| `Instrument` | object | Fluxo de definição de instrumentos |
| `MarketRecovery` | object | Fluxo de recuperação de mercado |
| `multicast_ip` | string | Endereço IPv4 multicast |
| `port` | int | Porta UDP (1024-65535) |

### 5.4 Flows por Canal

> **REGRA:** Cada canal possui **exatamente 3 flows fixos**:

| Flow Type | Descrição |
|-----------|-----------|
| Incremental | Dados incrementais de mercado |
| Instrument | Definição de instrumentos |
| MarketRecovery | Recuperação de estado de mercado |

**Não há conceito de Feed A/B no MVP.**

### 5.5 Limites de Canais

| Parâmetro | Valor |
|-----------|-------|
| **Canais por exchange (atual)** | > 40 (OPRA) |
| **Máximo estrutural suportado** | 48 canais |
| **Flows por canal** | 3 (fixos) |
| **Listeners máximos** | 144 (48 × 3) |

---

## 6. Arquitetura de Sockets Multicast

### 6.1 Estratégia de Socket

> **REGRA OBRIGATÓRIA:** 1 socket por (NIC, porta)

| Aspecto | Especificação |
|---------|---------------|
| **Granularidade** | Um socket por combinação única de (NIC, porta) |
| **Multicast join** | Mesmo socket pode fazer join em múltiplos grupos |
| **Bind** | `IPAddress.Any : port` |
| **Interface** | Definida via `AddMembership(multicast_ip, nic_ipv4)` |

### 6.2 Cenários Suportados

| Cenário | Comportamento |
|---------|---------------|
| Mesmo IP multicast com portas diferentes | Sockets diferentes |
| Porta igual com IPs multicast diferentes | Mesmo socket, múltiplos joins |
| NICs diferentes com mesma porta | Sockets diferentes |

### 6.3 Seleção de NIC

| Aspecto | Especificação |
|---------|---------------|
| **UI exibe** | Nome da interface de rede |
| **Internamente** | Usa o primeiro IPv4 da interface selecionada |

### 6.4 Configuração de Socket

| Parâmetro | Valor |
|-----------|-------|
| **Protocolo** | UDP |
| **Tipo de endereço** | IPv4 Multicast |
| **Reuso de endereço** | `SO_REUSEADDR` habilitado |
| **Buffer de recepção** | Configurável (padrão: 8 MB) |
| **IP_PKTINFO** | Habilitado para obter IP destino |

### 6.5 Demultiplexação de Pacotes

> **REGRA OBRIGATÓRIA:** Pacotes são roteados para flows pelo **IP multicast de destino**, não pelo IP de origem.

| Aspecto | Especificação |
|---------|---------------|
| **Método de recepção** | `ReceiveMessageFromAsync` |
| **Extração do destino** | `IPPacketInformation.Address` |
| **Roteamento** | Mapeamento `MulticastIP → FlowKey` |
| **Socket option** | `IP_PKTINFO` (PacketInformation) obrigatório |

**Justificativa:** Quando múltiplos grupos multicast compartilham a mesma porta, o IP de destino (grupo multicast) identifica corretamente o flow de origem do pacote.

---

## 7. Métricas (Escopo MVP)

### 7.1 Métricas Obrigatórias por Flow

| Métrica | Tipo | Descrição |
|---------|------|-----------|
| `bytes_per_second` | double | Taxa de bytes recebidos por segundo |
| `packets_per_second` | double | Taxa de pacotes recebidos por segundo |
| `last_timestamp` | DateTimeOffset | Timestamp do último pacote recebido |
| `status` | enum | Status atual do flow |

### 7.2 Janela de Métricas

| Parâmetro | Valor |
|-----------|-------|
| **Janela deslizante** | 500ms |
| **Buckets** | 5 × 100ms |
| **Histórico** | Sem média histórica |

### 7.3 Exibição de Timestamp

| Aspecto | Especificação |
|---------|---------------|
| **Propósito** | Apenas para exibição |
| **Fuso horário** | UTC-3 (Brasília) |

### 7.4 Status do Flow

| Status | Condição |
|--------|----------|
| **Receiving** | `now - last_timestamp <= 2 segundos` |
| **Não recebendo** | `now - last_timestamp > 2 segundos` |
| **Stopped** | Após comando Stop (explícito) |

### 7.5 Estrutura de Dados

```csharp
record FlowMetricsSnapshot
{
    FlowKey Key { get; }
    double BytesPerSecond { get; }
    double PacketsPerSecond { get; }
    DateTimeOffset? LastTimestampUtc { get; }
    FlowStatus Status { get; }
    string? Error { get; }
}

enum FlowStatus
{
    Stopped,
    Running,
    Error
}
```

### 7.6 Restrições de Armazenamento

| Aspecto | Regra MVP |
|---------|-----------|
| **Persistência em disco** | ❌ NÃO permitido |
| **Banco de dados** | ❌ NÃO permitido |
| **Histórico de métricas** | ❌ NÃO mantido |
| **Armazenamento** | ✅ Apenas em memória |

---

## 8. Comportamento de Start/Stop

### 8.1 Comportamento de Start

| Aspecto | Especificação |
|---------|---------------|
| **Atomicidade** | Inicia todos os canais selecionados de uma vez |
| **Pré-requisito** | NIC e pelo menos um canal selecionado |
| **Métricas** | Iniciam zeradas |

### 8.2 Comportamento de Stop

| Aspecto | Especificação |
|---------|---------------|
| **Atomicidade** | Encerra todos os canais ativos de uma vez |
| **Listeners** | São encerrados (leave multicast group) |
| **Métricas** | **Congelam** (não são resetadas) |
| **Status** | Exibe explicitamente "Stopped" para cada flow |

### 8.3 Ciclo de Vida do Listener

```
[Criado] → [JoinMulticastGroup] → [ReceiveLoop] → [LeaveMulticastGroup] → [Parado]
                                       ↑
                              CancellationToken.Cancel()
```

---

## 9. UI — Regras de Comportamento (WPF)

### 9.1 Princípios de Design

| Princípio | Regra |
|-----------|-------|
| **Minimalismo** | UI sem imagens, ícones decorativos ou elementos gráficos não-funcionais |
| **Funcionalidade** | Cada elemento de UI deve ter propósito operacional |
| **Responsividade** | UI nunca deve travar durante operações de rede |

### 9.2 Componentes Obrigatórios

| Componente | Comportamento |
|------------|---------------|
| **Seletor de Exchange** | Lista com seleção exclusiva (apenas uma exchange por vez) |
| **Lista de Canais** | Checkboxes gerados dinamicamente; permite seleção múltipla |
| **Checkboxes de Flows** | Ao selecionar canal, exibe checkboxes para Incremental, Instrument, MarketRecovery |
| **Seletor de NIC** | ComboBox listando interfaces de rede disponíveis (exibe nome) |
| **Botão Start** | Inicia recepção de todos os canais/flows selecionados |
| **Botão Stop** | Encerra recepção de todos os canais ativos |
| **Área de Métricas** | Exibe containers de canal com métricas por flow |

### 9.2.1 Seleção de Flows por Canal

| Aspecto | Especificação |
|---------|---------------|
| **Comportamento ao selecionar canal** | Automaticamente seleciona Incremental; Instrument e MarketRecovery desmarcados |
| **Flows disponíveis** | Incremental (Inc), Instrument (Inst), MarketRecovery (MR) |
| **Visibilidade dos checkboxes** | Apenas quando canal está selecionado |
| **Validação** | Pelo menos um flow deve estar selecionado por canal |
| **Flows não selecionados** | Exibem "Not monitored" na área de métricas |
| **Durante execução** | Checkboxes de flows desabilitados |

### 9.3 Regras de Interação

| Cenário | Comportamento |
|---------|---------------|
| Start sem seleção | Botão desabilitado ou mensagem de validação |
| Start com runtime ativo | Botão desabilitado |
| Stop sem runtime ativo | Botão desabilitado |
| Troca de seleção durante execução | **Proibido**; exigir Stop antes |

### 9.4 Atualização de Métricas na UI

> ⚠️ **REGRA CRÍTICA:** A UI **nunca** deve ser atualizada diretamente por evento de pacote recebido.

| Método | Permitido |
|--------|-----------|
| Timer com polling (500ms) | ✅ SIM |
| Evento por pacote recebido | ❌ NÃO |
| INotifyPropertyChanged por pacote | ❌ NÃO |

**Justificativa:** Pacotes podem chegar em taxas de milhares por segundo. Atualização por evento causaria travamento da UI.

---

## 10. UI — Layout da Output Window

### 10.1 Conceito de Container

| Aspecto | Especificação |
|---------|---------------|
| **Orientação** | UI orientada a canal |
| **Container** | 1 container horizontal por canal selecionado |
| **Conteúdo** | Container sempre mostra 3 flows |
| **Flows não monitorados** | Aparecem como "não monitorados" ou desabilitados |

### 10.2 Disposição em Duas Colunas

| Aspecto | Especificação |
|---------|---------------|
| **Colunas** | 2 colunas de containers |
| **Ordenação** | Canais ordenados numericamente |
| **Preenchimento** | Por pares (ímpar → esquerda, par → direita) |
| **Sobra** | Canal sozinho fica à esquerda |

### 10.3 Exemplo de Layout

**Canais selecionados:** 1, 2, 6, 7, 8, 10

```
┌─────────────────────┬─────────────────────┐
│      Canal 1        │      Canal 2        │
├─────────────────────┼─────────────────────┤
│      Canal 6        │      Canal 7        │
├─────────────────────┼─────────────────────┤
│      Canal 8        │      Canal 10       │
└─────────────────────┴─────────────────────┘
```

### 10.4 Conteúdo do Container de Canal

Cada container exibe:

```
┌─────────────────────────────────────────────────────────┐
│ Canal X                                                 │
├─────────────────┬─────────────────┬─────────────────────┤
│  Incremental    │   Instrument    │   MarketRecovery    │
│  PPS: 1234      │   PPS: 567      │   PPS: 89           │
│  BW: 1.2 MB/s   │   BW: 456 KB/s  │   BW: 12 KB/s       │
│  Last: 12:34:56 │   Last: 12:34:55│   Last: 12:34:50    │
│  Status: Recv   │   Status: Recv  │   Status: Recv      │
└─────────────────┴─────────────────┴─────────────────────┘
```

---

## 11. Regras de Execução

### 11.1 Restrições Durante Execução

| Aspecto | Regra |
|---------|-------|
| **Alteração de seleção** | Não permitida durante execução |
| **Troca de NIC** | Não permitida durante execução |
| **Troca de exchange** | Não permitida durante execução |
| **Alterações** | Só são permitidas após Stop |

### 11.2 Requisitos de Execução

| Requisito | Especificação |
|-----------|---------------|
| **Sistema Operacional** | Windows 10/11 x64 |
| **Dependências externas** | Nenhuma |
| **Privilégios** | Usuário padrão (não-administrador) |
| **Conectividade** | Acesso à rede multicast |
| **Persistência** | Sem persistência de dados |

---

## 12. Segurança e Performance

### 12.1 Validação de Inputs

| Aspecto | Regra |
|---------|-------|
| **IP multicast** | Validar range 224.0.0.0 - 239.255.255.255 |
| **Porta** | Validar range 1024-65535 |
| **YAML** | Validar estrutura e campos obrigatórios |

### 12.2 Performance no Hot-Path

| Aspecto | Regra |
|---------|-------|
| **Alocações** | Sem alocação no loop de recepção |
| **Buffers** | Reutilização via `ArrayPool<byte>` |
| **Logs** | Apenas agregados (sem log por pacote) |

### 12.3 Encerramento Limpo

| Aspecto | Regra |
|---------|-------|
| **Cancelamento** | Cooperativo via `CancellationToken` |
| **Sockets** | Leave multicast group antes de close |
| **Recursos** | Dispose de todos os recursos |

---

## 13. Estrutura de Pastas

```
/
├── Zapdos.exe              # Executável principal
└── exchanges/              # Pasta de configurações
    ├── B3-BMF-A.yaml
    └── ...
```

---

## 14. Regras de Governança do Projeto

### 14.1 Autoridade do Documento

> **Este documento (`truth.md`) é a fonte única de verdade do projeto.**

| Regra | Descrição |
|-------|-----------|
| **Precedência absoluta** | O `truth.md` tem precedência sobre comentários no código, decisões verbais ou implícitas |
| **Violação proibida** | Nenhum módulo pode violar as regras definidas neste documento |
| **Conflito de informação** | Em caso de conflito, o `truth.md` está correto; o código deve ser corrigido |

> **REGRA DE OPERAÇÃO:** NUNCA tente realizar a build, compilação ou publicação do código. Sempre execute somente as alterações nos arquivos.

### 14.2 Processo de Alteração

| Etapa | Ação |
|-------|------|
| 1 | Identificar necessidade de mudança arquitetural |
| 2 | Propor alteração explícita no `truth.md` |
| 3 | Revisar impacto em módulos existentes |
| 4 | Atualizar `truth.md` com nova versão |
| 5 | Somente então implementar mudança no código |

### 14.3 Versionamento

| Campo | Descrição |
|-------|-----------|
| **Versão** | Seguir SemVer (MAJOR.MINOR.PATCH) |
| **MAJOR** | Mudança breaking em arquitetura |
| **MINOR** | Adição de funcionalidade ou esclarecimento |
| **PATCH** | Correção de erro ou typo |

### 14.4 Regras de Codificação Derivadas

| Regra | Consequência |
|-------|--------------|
| Hardcode de IPs/portas no código | ❌ PROIBIDO — usar YAML |
| Lógica de UI em camada de runtime | ❌ PROIBIDO — separação de camadas |
| Atualização de UI por pacote | ❌ PROIBIDO — usar timer |
| Persistência de métricas no MVP | ❌ PROIBIDO — apenas memória |
| Interpretação semântica de flows no runtime | ❌ PROIBIDO — tratar como genérico |
| Reset de métricas no Stop | ❌ PROIBIDO — congelar valores |

---

## Histórico de Revisões

| Versão | Data | Descrição |
|--------|------|-----------|
| 1.0.0 | 2026-01-21 | Versão inicial — Definição completa do MVP |
| 2.0.0 | 2026-01-22 | Refatoração major: WPF obrigatório, remoção Feed A/B, socket por (NIC,porta), métricas 500ms/5 buckets, PPS, UTC-3, layout 2 colunas, Status explícito, congelamento de métricas |
| 2.1.0 | 2026-01-22 | Seleção de flows por canal (Inc/Inst/MR), demux por IP destino via IP_PKTINFO |
| 2.2.0 | 2026-01-24 | Aumento do limite de canais para 48 (suporte OPRA), atualização de listeners máximos para 144 |

---

**FIM DO DOCUMENTO**
