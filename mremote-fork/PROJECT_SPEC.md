# Fonte de Verdade — Especificações, Contratos e Regras do Projeto

> Nenhuma implementação pode divergir deste documento.
> Em caso de conflito: este documento prevalece sobre o código.
> Reporte antes de agir.

| **Versão** | 1.77.3-dev |
|---|---|
| **Atualizado em** | 2026-03-31 |

---

## Seção 0 — Injeção de Especialidade (Setup do Agente)

Para esta sessão, assuma o papel de um **Engenheiro de Software Sênior** com proficiência máxima na stack descrita abaixo. Esta atuação deve ser regida estritamente pelos protocolos definidos no `CONVENTIONS.md` deste repositório. Todas as suas decisões técnicas devem ser pautadas pelas melhores práticas destas tecnologias.

---

## Seção 1 — Visão Geral e Domínio

| Campo | Valor |
|---|---|
| **Objetivo** | Gerenciador de acessos remotos multiprotocolo listado nativamente no Windows |
| **Público / Ator** | Administradores de sistemas, profissionais de TI e desenvolvedores |
| **Fora de Escopo** | Suporte multiplataforma (nativamente Linux/macOS) nesta base de código |

---

## Seção 2 — Stack Tecnológica e Ambiente

| Camada | Tecnologia | Restrição / Detalhe |
|---|---|---|
| **Linguagem Base** | C# (C# 10+) | Código deve seguir convenções C#/.NET (.sln, .csproj) |
| **Framework Core** | .NET 6.0 Desktop Runtime | Aplicação Windows nativa usando WinForms e WPF (Windows 7.0 OS target mínimo) |
| **Design / UI** | DockPanelSuite, temas (.vstheme) e AxMSTSCLib | Uso extensivo de bibliotecas legadas e painéis acopláveis no Windows |
| **Arquitetura/Gestão** | Monolito Desktop | Forte acoplamento com o sistema operacional; módulos organizados por pastas (Connection, UI, Config) |
| **Persistência/Banco** | XML (confCons.xml) | Persistência exclusiva local em arquivos XML, sem bancos em nuvem |
| **Gerenciador Pacotes** | NuGet | Gerenciamento via `PackageReference` no arquivo `.csproj` |

---

## Seção 3 — Contratos de Integração e Estrutura

### 3.1 — Estrutura de Pastas

| Origem | Destino | Regra |
|---|---|---|
| `mRemoteNG\UI` | `mRemoteNG\Connection` | A camada de UI instancia e gerencia ações nos objetos de conexão (abrir, fechar) |

### 3.2 — Isolamento de Módulos

| Módulo A | Módulo B | Regra |
|---|---|---|
| `mRemoteNG\Config` | `Outros Módulos` | O repositório de configurações central coordena as definições para todo o ciclo de vida do app |

### 3.3 — Credenciais e Variáveis de Ambiente

| Variável | Origem | Regra |
|---|---|---|
| `Credenciais do Usuário` | `confCons.xml` | Devem ser rigorosamente criptografadas em repouso usando AES; senhas nunca devem ser logadas |

---

## Seção 4 — Regras de Negócio (RN) e Restrições Core

| Código | Descrição da Regra | Severidade |
|---|---|---|
| **RN-001** | Protocolos externos como SSH são invocados via wrapper (PuTTYNG ou componente SSH.NET) restrito ao MS Windows | CRITICAL |
| **RN-002** | O armazenamento local local/XML deve proteger dados sensíveis. Credenciais devem passar pelo sistema de criptografia integrado | CRITICAL |
| **RN-003** | Erros de conectividade e do app core devem ser logados através do `log4net` disponível | HIGH |

---

## Seção 5 — Convenções de Versionamento

<!-- OPCIONAL: Preencha apenas se o projeto adotar convenções formais de branches e commits.
     Caso não se aplique, substitua os valores por N/A. -->

| Campo | Valor |
|---|---|
| **Padrão de Commits** | N/A |
| **Estratégia Branches** | Feature Branch / Trunk-based em repositório forkado |
| **Branch Principal** | develop / main |
| **Padrão Nome Branch** | feat/, fix/, chore/ |
