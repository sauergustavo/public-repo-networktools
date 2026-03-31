#!/bin/bash

# URL do seu arquivo base no GitHub
URL_BASE="https://raw.githubusercontent.com/sauergustavo/base-ai-template/refs/heads/main/CONVENTIONS.md?token=GHSAT0AAAAAADUDMULLYDJB3P6NDFYTXOV42M3UTWQ"
ARQUIVO_FINAL="CONVENTIONS.md"
CACHE_FILE=".ai-context-cache"

echo "Iniciando sincronizacao do CONVENTIONS.md..."

# Verifica se o cache ja existe. Se nao, pergunta ao usuario.
if [ ! -f "$CACHE_FILE" ]; then
    echo "Configuracao inicial do projeto detectada."
    read -p "Qual a linguagem/framework deste projeto? " INPUT_LINGUAGEM
    read -p "Qual o objetivo principal deste projeto? " INPUT_OBJETIVO
    
    # Salva as respostas no cache oculto
    echo "LINGUAGEM=\"$INPUT_LINGUAGEM\"" > "$CACHE_FILE"
    echo "OBJETIVO=\"$INPUT_OBJETIVO\"" >> "$CACHE_FILE"
else
    # Carrega as variaveis do cache silenciosamente
    source "$CACHE_FILE"
    INPUT_LINGUAGEM=$LINGUAGEM
    INPUT_OBJETIVO=$OBJETIVO
fi

# Baixa as regras atualizadas da nuvem
curl -s "$URL_BASE" -o regras_temp.md

if [ ! -f "regras_temp.md" ] || [ ! -s "regras_temp.md" ]; then
    echo "Erro: Nao foi possivel baixar as regras da URL."
    exit 1
fi

# Monta o arquivo final injetando o contexto no cabecalho
cat << EOF > "$ARQUIVO_FINAL"
# Contexto e Objetivo do Projeto
Contexto: Voce e um desenvolvedor senior, especialista em $INPUT_LINGUAGEM.
Objetivo: Auxiliar na criacao deste software com foco em $INPUT_OBJETIVO.

EOF

# Adiciona as regras baixadas logo abaixo do cabecalho
cat regras_temp.md >> "$ARQUIVO_FINAL"

# Limpa o arquivo temporario
rm regras_temp.md

# Autoexclusao do manual do template na raiz do projeto (um nivel acima)
if [ -f "../README.md" ]; then
    rm "../README.md"
    echo "Manual do template (README.md) removido da raiz."
fi

echo "Arquivo CONVENTIONS.md gerado e atualizado com sucesso!"
