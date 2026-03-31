#!/bin/bash

echo "Iniciando o isolamento dos arquivos de IA em todas as subpastas..."

# 1. Adiciona as regras globais ao .gitignore raiz
cat <<EOT >> .gitignore

# Arquivos de Instrucao de IA e Setup Privado (Global)
**/CONVENTIONS.md
**/.ai-context-cache
**/update-conventions.sh
**/.agent/
**/.github/
setup-public-repo.sh
EOT

# 2. Remove os arquivos do cache do Git em qualquer nivel de diretorio (mantem no disco local)
find . -name "CONVENTIONS.md" -exec git rm --cached {} + 2>/dev/null
find . -name ".ai-context-cache" -exec git rm --cached {} + 2>/dev/null
find . -name "update-conventions.sh" -exec git rm --cached {} + 2>/dev/null
git rm -r --cached .agent/ 2>/dev/null
git rm -r --cached .github/ 2>/dev/null
git rm --cached setup-public-repo.sh 2>/dev/null

# 3. Consolida a alteracao
git add .gitignore
git commit -m "chore: oculta base de IA e scripts de todas as subpastas do rastreamento publico"

echo "Feito! A Fonte da Verdade e os scripts agora existem apenas na sua maquina."
