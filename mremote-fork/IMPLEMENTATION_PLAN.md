# Plano de Implementação (Claude Prompt-Ready)
>
> **Projeto**: mRemoteNG (C# .NET 6.0 Desktop Runtime / WinForms)
> **Goal**: Implementar Variáveis Globais Dinâmicas e Sistema Modular de I/O de Configurações.
> **Instrução de Operação para IA**: Atue no Modo EXECUTE seguindo rigorosamente as fases modulares abaixo. Conclua e valide uma fase inteira via logs/testes estáticos antes de prosseguir para a próxima. O `PROJECT_SPEC.md` é a sua fonte de verdade no projeto.

## 1. Regras Arquiteturais e Restrições Acordadas

* **Sintaxe de Variável:** A engine de interpolação usará o formato com chaves puras explícitas: `{NOME_DA_VARIAVEL}`.
* **Zero Alteração de Esquema Central:** Os campos padrões nativos do mRemoteNG (`Username`, `Password`, `RDGatewayHostname` etc.) **NÃO DEVEM ser substituídos nem novos campos criados no XML legado da árvore**. Apenas use a Interpolação/Resolução das *Strings* no evento imediatamente anterior à abertura das portas/conexão pelo protocolo.
* **Fallback Obrigatório:** Caso o texto lido dos campos não contenha as chaves ou a variável não exista no repositório global, a *string textual será usada diretamente* (comportamento nativo original mantido aos usuários).
* **Armazenamento Padrão de Configurações:** `%APPDATA%\mRemoteNG`
* **Separação:**
  * Um arquivo `mRemoteNG_credentials.xml` (Com senhas passadas pelo sistema de criptografia AES interno do mRemoteNG baseado em sua Connection API).
  * Um arquivo `mRemoteNG_gateways.xml` (Exposto em texto puro).

---

## FASE 1: I/O, Repositórios e Persistência Padrão

**Objetivo**: Criar classes bases (POCO), Gestor de Serialização e Criptografia.

* **1. Crie os Modelos**:
  * `mRemoteNG\Config\Variables\CredentialVariable.cs` (`VariableName`, `Username`, `Password`, `Domain`)
  * `mRemoteNG\Config\Variables\GatewayVariable.cs` (`VariableName`, `RDGatewayHostname`, `SSHTunnelConnectionName`)
* **2. Crie o Gerenciador Central**:
  * `VariablesManager.cs`: Serviço que lê/escreve a `List<T>` de seus arquivos isolados em `%APPDATA%\mRemoteNG`.
  * Garanta o uso estritamente nativo das ferramentas criptográficas do projeto original para a variável de *Password* do Credentials.
* **3. Criteŕios de Conclusão**: O programa deve ler ou criar estes dois arquivos limpos (vazios) perfeitamente na inicialização (`App\Initialization\CredsAndConsSetup.cs` ou evento atrelado ao *boot*).

---

## FASE 2: Motor de Interpolação e Fallback (Engine Layer)

**Objetivo**: Fazer os protocolos em tempo real desempacotarem uma string identificada como variável pelas credenciais/dados no Gerenciador.

* **1. Desenvolva o Resolvedor**:
  * `VariableResolverService.cs`: Varre expressões via `String.StartsWith("{")` e substitui pelo metadado carregado na memória do `VariablesManager`.
* **2. Intercepte o Protocolo Base**:
  * Identifique o ciclo terminal usado instantes antes de executar o *Remote Desktop* ou *SSH* (`mRemoteNG.Connection.Protocol.*`).
  * Injete o comando do Resolver clonando/substituindo temporariamente as propriedades `ConnectionInfo.Username`, `Password`, `Domain` e `Gateways` para uso da Thread primária da API MSTSCLib/Putty, **SEM GRAVAR os valores brutos expostos de volta na tela WinForms nem salvar na hierarquia em memória de `confCons.xml`**.
* **3. Critérios de Conclusão**: Testes unitários do Resolver confirmando que `{VAR-PROD}` injeta o usuário "admin", e um usuário "joao" direto não injeta nem quebra a string.

---

## FASE 3: I/O Modular e Backups (Camada de Gestão de Arquivos)

**Objetivo**: Implementar e separar as responsabilidades puras do salvamento manual e Backup.

* **1. Refatoração do Auto-Backup (Vital):**
  * Modifique a classe responsável por *Zipar/Criar*.BAK do sistema (`FileBackupCreator.cs`).
  * Inclua dinamicamente `mRemoteNG_credentials.xml` e `mRemoteNG_gateways.xml` ao array de cópias seguras diárias ao lado de `confCons.xml`.
* **2. Expansão dos Menus File > Save:**
  * Em `mRemoteNG\UI\Menu\msMain\FileMenu.cs`, modifique o menu para criar subopções explicitamente pedidas pelo usuário: *"Save All"*, *"Save Connections Only"*, *"Save Credentials Only"* e *"Save Gateways Only"*. Ligar os *handlers* diretamente ao `VariablesManager`.
* **3. Critérios de Conclusão**: Apertando *Save Credentials Only* o "last modified date" (Data Vistoria do Sistema de Arquivos Windows) muda apenas de `mRemoteNG_credentials.xml` sendo atualizado no disco.

---

## FASE 4: Interface do Usuário (UI / Tool)

**Objetivo**: Adicionar Painel em tela para o usuário Final editar suas variáveis.

* **1. Desenvolvimento Form:**
  * `frmGlobalVariables.cs` e `.Designer.cs`. Uma janela modular com componentes *WinForms*.
  * Crie um TabControl (Aba 1: Credentials | Aba 2: Gateways).
  * Usando DataGridView (ou os ListView adaptados do mRemoteNG), implante e associe eventos de *DataSource* de Add, Edit, Remove conectando nativamente às listas do **Fase 1**.
* **2. Chamada de Sistema**: No menu principal (ex: Aba *"Tools" / "View"*), crie o botão "Gerenciador de Variáveis Globais" referenciando o `.ShowDialog()` da janela anterior.
* **3. Critérios de Conclusão da Fase**:
    1. O usuário é capaz de abrir a janela, clicar "+ Novo Gateway Variável".
    2. Digitar Nome: `{GW_AMAZON}`, URL: `198.2.x`. Salvar.
    3. Criar e Acessar uma Conexão da UI digitando em RDP Gateway Hostname `{GW_AMAZON}`.
    4. O sistema conecta nativamente na rota da AWS.
