# Zapdos v2.2.0 - QA Validation Checklist
**Analista**: _________________________
**Data**: _________________________
**Build**: v2.2.0

---

## 🎯 Objetivo
Validar melhorias críticas de produção antes de deploy em Windows Server.

**Tempo estimado**: 2-3 horas

---

## ✅ Pré-requisitos

### Ambiente de Teste
- [ ] Windows 10/11 ou Windows Server 2019/2022
- [ ] .NET 8.0 Desktop Runtime instalado
- [ ] Permissões de administrador (para testes de rede)
- [ ] 2 terminais PowerShell abertos (um para logs, um para comandos)

### Ferramentas
- [ ] Notepad++ ou VSCode (para monitorar logs)
- [ ] Process Explorer (opcional - para monitorar threads)
- [ ] Wireshark (opcional - para capturar multicast)

---

## 📋 Testes Funcionais

### TC-001: Startup e Shutdown
**Objetivo**: Verificar inicialização limpa e flush de logs

**Passos**:
1. [ ] Abrir `%LOCALAPPDATA%\Zapdos\logs\startup.log` no Notepad++
2. [ ] Executar `Zapdos.exe`
3. [ ] Verificar mensagem: `[2026-XX-XX XX:XX:XX] App.ctor | App constructor reached`
4. [ ] Fechar aplicação (Alt+F4)
5. [ ] Verificar que não há exceções no `startup.log`

**Critério de Aceitação**: ✅ Startup sem erros, shutdown limpo

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-002: Validação de IP Multicast
**Objetivo**: Garantir que apenas IPs multicast válidos são aceitos

**Passos**:
1. [ ] Abrir aba "Sender"
2. [ ] Interface: usar IP local (verificar com `ipconfig`)
3. [ ] Testar IPs **inválidos**:
   - [ ] `192.168.1.1` (unicast) → Deve rejeitar
   - [ ] `127.0.0.1` (loopback) → Deve rejeitar
   - [ ] `255.255.255.255` (broadcast) → Deve rejeitar
   - [ ] `240.0.0.1` (fora de range) → Deve rejeitar
4. [ ] Testar IPs **válidos**:
   - [ ] `224.0.0.1` → Deve aceitar
   - [ ] `239.255.255.255` → Deve aceitar

**Critério de Aceitação**: ✅ Mensagem clara: "Range válido: 224.0.0.0 a 239.255.255.255"

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-003: Rate Limiting (10ms mínimo)
**Objetivo**: Prevenir flood de rede

**Passos**:
1. [ ] Clicar "Advanced Options"
2. [ ] Interval: `5` (ms)
3. [ ] Clicar "Confirm"
4. [ ] Clicar "Start"

**Critério de Aceitação**: ✅ MessageBox: "Intervalo mínimo: 10ms (máx 100 pps)"

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-004: Envio Multicast Válido
**Objetivo**: Verificar envio bem-sucedido

**Passos**:
1. [ ] Interface: IP local
2. [ ] Multicast: `239.255.0.1`
3. [ ] Port: `50000`
4. [ ] Duration: `10` (segundos)
5. [ ] Interval: `1000` (ms)
6. [ ] TTL: `1`
7. [ ] Clicar "Start"
8. [ ] Aguardar 10 segundos
9. [ ] Verificar status: "Completo" (verde)
10. [ ] Verificar contador: ~10 pacotes enviados

**Critério de Aceitação**: ✅ Status "Completo", contagem ~10 packets

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-005: Logging Estruturado
**Objetivo**: Verificar logs com contexto completo

**Passos**:
1. [ ] Abrir `filelog.txt` (na pasta do Zapdos.exe) no Notepad++
2. [ ] Habilitar "Tail -f" (View → Monitoring → Start Monitoring)
3. [ ] Executar TC-004 novamente
4. [ ] Verificar entrada no log com formato:
   ```
   YYYY-MM-DD HH:MM:SS | --- Sender Start ---
   YYYY-MM-DD HH:MM:SS | Interface: X.X.X.X, Multicast: 239.255.0.1:50000, Duration: 10s, Interval: 1000ms, TTL: 1, PacketSize: 512
   ```

**Critério de Aceitação**: ✅ Log contém todos os parâmetros

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-006: Error Logging (Interface Inválida)
**Objetivo**: Verificar log de erros com contexto

**Passos**:
1. [ ] Interface: `192.168.255.254` (IP inexistente)
2. [ ] Multicast: `239.255.0.1`
3. [ ] Clicar "Start"
4. [ ] Verificar erro na UI
5. [ ] Verificar `filelog.txt` contém:
   ```
   [MulticastTester] SocketException - Interface: 192.168.255.254, Multicast: 239.255.0.1:50000, Error: ..., ErrorCode: ...
   ```

**Critério de Aceitação**: ✅ Log contém ErrorCode e contexto completo

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

## 🔥 Testes de Stress

### TC-101: Concurrent Start/Stop
**Objetivo**: Verificar thread-safety

**Passos**:
1. [ ] Configurar envio válido (Duration: 5s)
2. [ ] Executar sequência rápida:
   - Start → aguardar 1s → Stop
   - Start → aguardar 1s → Stop
   - Start → aguardar 1s → Stop
   - (Repetir 10x)
3. [ ] Verificar que não há crashes
4. [ ] Verificar `filelog.txt` sem corrupção (arquivo legível)

**Critério de Aceitação**: ✅ Sem crashes, logs consistentes

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-102: Log Rotation (10 MB)
**Objetivo**: Verificar rotação automática

**Setup PowerShell**:
```powershell
# Script para gerar 10MB de logs
1..100000 | ForEach-Object {
    # Forçar erro para log (interface inválida)
    # Executar Sender com IP 192.168.255.254
}
```

**Passos**:
1. [ ] Anotar tamanho inicial de `filelog.txt`
2. [ ] Executar script acima (ou manualmente forçar 100+ erros)
3. [ ] Aguardar até `filelog.txt` atingir ~10 MB
4. [ ] Verificar criação de `filelog_YYYYMMDD_HHMMSS.txt`
5. [ ] Verificar novo `filelog.txt` iniciado (pequeno)
6. [ ] Continuar até ter 6+ arquivos
7. [ ] Verificar que apenas **6 arquivos** existem (1 atual + 5 rotacionados)

**Critério de Aceitação**: ✅ Max 6 arquivos, rotação automática, cleanup de antigos

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

### TC-103: High Volume Logging
**Objetivo**: Testar BlockingCollection sob stress

**Setup PowerShell** (executar em paralelo ao Zapdos):
```powershell
# Forçar 1000 erros rápidos (< 10s)
1..1000 | ForEach-Object -Parallel {
    # Enviar com interface inválida
} -ThrottleLimit 50
```

**Passos**:
1. [ ] Executar script acima
2. [ ] Verificar que app não trava
3. [ ] Verificar `filelog.txt` contém ~1000 entradas (pode ter perdas se queue overflow)
4. [ ] Verificar que não há corrupção (arquivo legível)

**Critério de Aceitação**: ✅ App responsivo, logs legíveis (perda aceitável se > 1000 msgs em < 1s)

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

## 🔒 Testes de Segurança

### TC-201: YAML Path Traversal
**Objetivo**: Impedir acesso fora de `exchanges/`

**Passos** (requer debug/código):
```csharp
// Em teste unitário ou console app
YamlConfigLoader.LoadFromFile("../../windows/system32/config.yaml");
```

**Critério de Aceitação**: ✅ `UnauthorizedAccessException` lançada

**Resultado**: [ ] PASS [ ] FAIL [ ] N/A (sem acesso ao código)
**Notas**: _______________________________________________________________

---

### TC-202: YAML Bomb (DoS)
**Objetivo**: Prevenir arquivo gigante

**Setup**:
1. [ ] Criar `test.yaml` com 6 MB (copiar/colar conteúdo grande)
2. [ ] Colocar em `exchanges/`
3. [ ] Tentar carregar no Receiver

**Critério de Aceitação**: ✅ Erro: "Configuration file is too large (... bytes). Maximum allowed size is 5242880 bytes (5 MB)"

**Resultado**: [ ] PASS [ ] FAIL
**Notas**: _______________________________________________________________

---

## 📊 Testes de Performance

### TC-301: Startup Time
**Objetivo**: Baseline de inicialização

**Passos**:
1. [ ] Medir tempo de duplo-clique em `Zapdos.exe` até UI totalmente renderizada
2. [ ] Repetir 3x, calcular média

**Critério de Aceitação**: ✅ < 2 segundos

**Resultado**: _______ ms (média)
**Status**: [ ] PASS [ ] FAIL

---

### TC-302: Memory Footprint
**Objetivo**: Baseline de memória

**Passos**:
1. [ ] Abrir Task Manager → Details → Zapdos.exe
2. [ ] Anotar "Memory (Private Working Set)" após startup
3. [ ] Executar 1 envio de 60 segundos
4. [ ] Anotar memória durante envio
5. [ ] Aguardar 30s após stop
6. [ ] Anotar memória final

**Critério de Aceitação**: ✅ < 100 MB durante operação

**Resultado**:
- Startup: _______ MB
- Durante envio: _______ MB
- Após stop: _______ MB
**Status**: [ ] PASS [ ] FAIL

---

## 🔍 Code Review (Opcional)

### Itens de Checklist
- [ ] Código segue padrões C# (.NET 8)
- [ ] Sem warnings do compilador
- [ ] Nullable reference types habilitado e respeitado
- [ ] Exception handling adequado (não swallow genérico)
- [ ] Logs estruturados (não `Console.WriteLine`)
- [ ] Thread-safety onde necessário
- [ ] Dispose/IDisposable implementado corretamente

**Revisor**: _________________________
**Data**: _________________________

---

## 📝 Sumário de Resultados

### Contagem de Testes
- **Funcionais**: _____ / 6 PASS
- **Stress**: _____ / 3 PASS
- **Segurança**: _____ / 2 PASS
- **Performance**: _____ / 2 PASS

### Severidade de Falhas (se houver)
- [ ] 🔴 **Blocker**: Impede deploy em produção
- [ ] 🟠 **Critical**: Deve ser corrigido antes de v2.3.0
- [ ] 🟡 **Major**: Pode ser corrigido em hotfix
- [ ] 🟢 **Minor**: Registrar para backlog

---

## ✅ Decisão Final

**Status da Release**:
- [ ] ✅ **APROVADO** para produção
- [ ] ⚠️ **APROVADO COM RESSALVAS** (listar abaixo)
- [ ] ❌ **REJEITADO** (listar blockers abaixo)

**Ressalvas/Blockers**:
____________________________________________________________________________
____________________________________________________________________________
____________________________________________________________________________

**Assinatura QA Lead**: _________________________
**Data**: _________________________

---

## 📎 Anexos

### Logs Coletados
- [ ] `startup.log` anexado
- [ ] `filelog.txt` anexado (amostra)
- [ ] Screenshots de erros (se aplicável)

### Ambiente de Teste
- **OS**: _______________________________________________________________
- **.NET Version**: _______________________________________________________________
- **CPU**: _______________________________________________________________
- **RAM**: _______________________________________________________________
- **NIC**: _______________________________________________________________
