# DECISIONS.md — Registro de Decisões Técnicas

> Arquivo de apoio ao `PROJECT_SPEC.md`.
> Registra decisões técnicas estruturais tomadas durante sessões de desenvolvimento que ainda não foram formalizadas no Spec, ou que são granulares demais para ele.
>
> **Protocolo de uso pelo agente:** leitura e escrita ocorrem EXCLUSIVAMENTE sob requisição ou autorização explícita do usuário. O agente nunca acessa este arquivo por iniciativa própria.

---

## Template de Entrada

```markdown
## [DECISAO-000] — [Título curto e descritivo]

- **Data:** YYYY-MM-DD
- **Contexto:** Por que essa decisão surgiu. Qual problema ou ambiguidade motivou a escolha.
- **Decisão:** O que foi escolhido e como deve ser aplicado.
- **Alternativas descartadas:** O que foi considerado e por que foi rejeitado. (opcional)
- **Impacto:** Arquivos, módulos ou domínios afetados.
- **Status:** `ativo` | `superado` | `pendente-de-spec`
```

> `superado`: a decisão foi substituída por uma entrada mais recente ou incorporada ao PROJECT_SPEC.md.
> `pendente-de-spec`: deve ser migrada para o PROJECT_SPEC.md em uma revisão futura.

---

## Decisões

<!-- Insira as entradas abaixo, em ordem cronológica crescente. -->