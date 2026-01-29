# Zapdos

## Visão Geral

O Zapdos é um software projetado para realizar testes de recebimento Multicast de alta performance e precisão. Ele utiliza arquivos de configuração `.YAML` para criar janelas dinâmicas e automáticas para análise de fluxos pré-definidos, facilitando a validação de dados de mercado e outros fluxos de rede.

Além da análise automatizada, o sistema oferece:

- **Escuta Manual**: Abertura de canais de escuta específicos para testes isolados de fluxos padronizados.
- **Gerador de Fluxo Multicast**: Funcionalidade integrada para criar e enviar fluxos multicast para testes, permitindo loopback (envio para o próprio servidor) ou envio para outros destinos, com parâmetros avançados de configuração.

## Requisitos de Sistema e Compilação

O projeto foi desenvolvido para ser compilado utilizando o **.NET SDK 8**.

**Plataformas Alvo:**

- Windows (x64)
- Windows (arm64)

Para compilar o projeto, certifique-se de ter o SDK instalado e execute o build voltado para a arquitetura desejada.

## Como Utilizar

Siga os passos abaixo para operar o software:

1. **Iniciar o Software**: Abra a aplicação compilada.
2. **Seleção de Fluxo**: Escolha o tipo de fluxo desejado com base nas *exchanges* (bolsas) padrão listadas ou selecione a operação manual.
3. **Configuração de Rede**: Preencha o endereço IP da interface de rede que será utilizada para receber o fluxo multicast.
4. **Seleção de Canais**: Marque os canais desejados e os tipos de fluxos que deseja analisar (a configuração disponível baseia-se nos padrões definidos nos arquivos YAML carregados).
5. **Execução**: Inicie o teste. O sistema começará a processar e validar os dados recebidos. Valide o *output* apresentado na tela.
6. **Parada**: O teste pode ser interrompido a qualquer momento pelo usuário.

> **Recomendação Importante:** Recomenda-se o uso de poucos canais simultaneamente para evitar instabilidade tanto no software quanto na máquina onde os testes estão sendo executados, devido ao alto volume de dados que fluxos multicast podem trafegar.
