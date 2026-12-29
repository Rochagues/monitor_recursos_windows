# Plano do projeto

Situação: **aprovado**, com os padrões sugeridos na seção 11. Em andamento: fase (a). Requisitos em [ESPECIFICACAO.md](ESPECIFICACAO.md).

Nome provisório usado abaixo: `PainelPC`.

## 1. Decisões de stack

| Item | Escolha | Motivo |
|---|---|---|
| Linguagem | C# / .NET 10 (LTS), x64 | Conforme a especificação |
| Interface | **WPF** (MVVM com CommunityToolkit.Mvvm) | Grade com virtualização e ordenação madura, sem depender do Windows App SDK, instalação simples por MSI |
| Histórico | SQLite (Microsoft.Data.Sqlite), modo WAL | Local, um único arquivo |
| APIs do Windows | CsWin32 (P/Invoke gerado), PDH, ETW (TraceEvent) | Acesso direto, sem serviços externos |
| Gráficos | ScottPlot | Leve e offline |
| Instalador | WiX Toolset (versão a decidir, ver pergunta 5) | MSI por máquina em `Program Files` |
| Publicação | Autocontida (inclui o runtime .NET) | Instala sem internet. O MSI fica maior |

Não proponho trocar a stack.

## 2. Arquitetura

```
┌──────────────────────── sessão do usuário (sem admin) ─────────────────────┐
│ PainelPC.exe (WPF + ícone na bandeja)                                      │
│   Interface ── Classificação ── Notas ── Planejador de otimizações         │
│        │                │                                                  │
│   Coletores padrão      └── SQLite + base de conhecimento                  │
│   Ações no próprio perfil (HKCU, temporários do usuário, plano de energia) │
└───────────────┬────────────────────────────────────────────────────────────┘
                │ named pipe (ACL restrita, mensagens tipadas)
┌───────────────▼──────────── elevado, somente sob demanda (UAC) ────────────┐
│ PainelPC.Elevado.exe                                                       │
│   modo coleta:  ETW de rede e disco por processo (somente leitura)         │
│   modo execução: lista fechada de ações já aprovadas; revalida e encerra   │
└────────────────────────────────────────────────────────────────────────────┘
```

### Projetos da solução

```
src/PainelPC.Core      regras, classificação, notas, plano/desfazer (sem dependência do Windows)
src/PainelPC.Windows   coletores, assinatura digital, serviços, tarefas, inicialização
src/PainelPC.Data      SQLite, migrações, retenção
src/PainelPC.App       WPF
src/PainelPC.Elevado   coletor ETW e executor de ações
installer/             WiX
tests/                 xUnit (unidade e integração)
docs/
```

### Princípios de segurança

- O processo elevado não aceita comandos livres, scripts ou caminhos arbitrários. Só ações de uma lista fechada, com parâmetros validados.
- Os bloqueios de itens críticos e protegidos ficam **no código** e são revalidados pelo processo elevado. A base de conhecimento editável não consegue desbloqueá-los.
- Processos são identificados por PID **e** horário de criação, para não agir sobre um PID reutilizado.
- Binários em `Program Files`, onde um usuário comum não pode substituí-los.
- Se a elevação usar outra conta de administrador, as alterações no perfil do usuário continuam sendo feitas pelo processo não elevado.

### Offline e sem telemetria

O app não abre conexões de rede. A verificação de assinatura usa apenas o cache local (sem consultar revogação online). Um teste confirmará a ausência de tráfego.

### Consumo do próprio app

| Estado | Amostragem | Meta |
|---|---|---|
| Janela aberta | 2 s (ajustável) | medir e informar; sem meta na especificação |
| Repouso (bandeja) | 10 s | CPU < 2% em média de 5 min; memória privada < 200 MB, somando todos os processos do app |

O consumo do próprio app aparece na interface. Assinaturas digitais são verificadas uma vez e guardadas em cache. A meta será medida em cada fase, não só no final.

## 3. Telas

1. **Visão geral:** nota geral, totais de CPU, RAM, disco, rede e GPU, maiores consumidores e alertas.
2. **Processos:** grade em árvore, agrupada por aplicativo, com painel de detalhes.
3. **Inicialização, serviços e tarefas:** três abas com as mesmas colunas de análise.
4. **Histórico:** gráficos por aplicativo, consumo constante, picos e possíveis vazamentos.
5. **Notas:** cada nota com fórmula, métricas, período, causas e melhorias por impacto, risco e esforço.
6. **Otimizações:** propostas, simulação, aprovação item a item e resultado.
7. **Alterações:** log, "Desfazer" e comparação antes/depois.
8. **Conhecimento e ignorados:** editar regras do usuário e a lista "sempre ignorar".
9. **Configurações:** coleta, retenção, métricas detalhadas, início com o Windows.

Esboço da tela de Processos:

```
┌ Pesquisar [__________]  Categoria [Todas ▾]  [x] Agrupar  [Métricas detalhadas 🛡] ┐
│ Nome        CPU   RAM   Disco  Rede  GPU  Categoria  Recomendação  Confiança     │
│ ▸ App (n)   ...   ...   ...    ...   ...  ...        ...           ...           │
├──────────────────────────────────────────────────────────────────────────────────┤
│ Detalhes: descrição · fabricante · caminho · assinatura · processo pai ·         │
│ serviços hospedados · motivo · o que acontece se fechar · [Adicionar à ação]     │
└──────────────────────────────────────────────────────────────────────────────────┘
```

Acessibilidade: navegação por teclado, temas claro e escuro, e recomendação sempre em texto (nunca só por cor).

## 4. Modelo de dados (SQLite)

| Tabela | Campos principais |
|---|---|
| `aplicativo` | id, chave (caminho + assinante), nome, fabricante, pasta |
| `executavel` | id, aplicativo_id, caminho, tamanho, modificado_em, hash_sha256, assinatura_estado, assinante, versao |
| `sessao_processo` | id, executavel_id, pid, criado_em, encerrado_em, pai_id, linha_comando_mascarada |
| `item_inicializacao` | id, tipo (registro, pasta, tarefa, serviço), local, nome, alvo, habilitado, visto_em |
| `servico` | nome, exibicao, tipo_inicio, estado, conta, pid, dependencias |
| `amostra_10s` | instante, aplicativo_id, cpu, ram_privada, ram_conjunto, es_bytes, disco_bytes, rede_bytes, gpu |
| `agregado_1min`, `agregado_1h` | instante, aplicativo_id, média, máximo e nº de amostras por métrica |
| `amostra_sistema` | instante, totais, fila e latência de disco, paginação, DPC, temperatura, espaço livre |
| `classificacao` | item, categoria, recomendacao, motivo, efeito_fechar, confianca, regra_id, sinais_suspeita |
| `regra_usuario` | id, criterios_json, categoria, recomendacao, descricao, ativa |
| `ignorado` | id, criterios_json, motivo, criado_em |
| `calculo_nota` | instante, area, valor (nulo = não disponível), versao_formula, janela_inicio, janela_fim, detalhes_json |
| `plano`, `acao` | tipo, alvo, estado_anterior_json, estado_novo_json, risco, aprovado, simulado, resultado, ponto_restauracao, desfeito_em |
| `log` | instante, nível, evento, acao_id |

- Métrica sem medição fica `NULL`, nunca zero.
- Retenção inicial: 10 s por 24 h, 1 min por 30 dias, 1 h por 1 ano, com teto de 500 MB (configurável). O tamanho real será medido na fase (a).
- Linhas de comando podem conter senhas e tokens: são mascaradas antes de gravar.
- Banco e log ficam em `%LOCALAPPDATA%\PainelPC`.

## 5. Classificação

Ordem de avaliação. A primeira camada que decide um bloqueio prevalece.

1. **Críticos:** lista fixa (System, Registry, smss, csrss, wininit, winlogon, services, lsass etc.), indicador de processo crítico e nível de proteção do Windows. "Não fechar", bloqueado. Se um processo usa um desses nomes mas o caminho ou a assinatura provam que não é o do Windows, vai para "Investigar". Se não for possível verificar, permanece bloqueado.
2. **Protegidos:** antivírus e firewall registrados na Central de Segurança, Windows Update, agentes corporativos (Intune, Configuration Manager, EDR, VPN e outros). Não podem ser desativados.
3. **Regras do usuário:** podem deixar a recomendação mais cautelosa ou personalizar descrições, nunca superar as camadas 1 e 2.
4. **Base de conhecimento embarcada:** regras que exigem assinante, caminho ou tipo de serviço. Uma regra só com o nome é rejeitada na validação.
5. **Heurísticas:** dependências, janela visível, pasta de instalação, fabricante.
6. **Sem correspondência:** "desconhecido", com "Avaliar" ou "Investigar". **Nunca "Pode fechar"** (garantido por teste).

**Sinais de suspeita:** sem assinatura, executando de pasta temporária, nome parecido com o de um binário do Windows, binário do Windows fora da pasta correta. O texto exibido é "merece verificação", sem afirmar que é malware.

**Confiança:** alta (regra da base com assinatura válida), média (assinante conhecido e heurísticas concordando), baixa (evidência parcial).

## 6. Notas (proposta inicial)

Cada métrica vira pontos de 0 a 100: `P(x; bom, ruim)` vale 100 se `x ≤ bom`, 0 se `x ≥ ruim` e varia linearmente entre os dois. Para métricas em que mais é melhor, o sentido se inverte. `p95` é o percentil 95.

| Área | Fórmula inicial |
|---|---|
| CPU | 0,6·P(uso médio; 20%, 90%) + 0,4·P(fila por núcleo p95; 1, 4) |
| Memória | 0,5·P(RAM em uso média; 60%, 95%) + 0,3·P(commit/limite p95; 60%, 95%) + 0,2·P(páginas lidas/s p95; 50, 1000) |
| Disco | 0,7·P(latência p95; 10 ms, 100 ms) + 0,3·P(tempo ativo médio; 20%, 90%) |
| GPU | P(uso em repouso p95; 20%, 90%), somente sem jogo ou app em tela cheia |
| Inicialização | 0,7·P(duração do último boot; 30 s, 120 s) + 0,3·P(itens habilitados; 5, 25) |
| Segundo plano | 0,6·P(CPU de 2º plano média; 3%, 25%) + 0,4·P(RAM de 2º plano; 15%, 50% do total) |
| Temperatura | P(p95; limite bom, limite ruim) por tipo de sensor; o pior sensor define a nota |
| Espaço livre | P(% livre no disco do sistema; 25%, 5%), invertida |
| Fluidez | 0,4·P(% do tempo com janela sem resposta; 0%, 2%) + 0,3·P(latência de agendamento p95; 5 ms, 50 ms) + 0,3·P(DPC+interrupção p95; 2%, 10%) |

**Nota geral:** média ponderada somente das notas disponíveis: memória 20, disco 20, fluidez 20, CPU 15, inicialização 10, segundo plano 5, espaço 5, GPU 3, temperatura 2. A tela lista o que ficou de fora. Com menos de 60% do peso disponível, a geral fica "não disponível".

- Os limites são heurísticas minhas, não um padrão do Windows. A tela os mostra e eles serão calibrados em máquinas reais.
- Se faltar uma métrica de uma área, a área fica "não disponível". Os pesos não são redistribuídos dentro dela.
- Janela mínima de 15 minutos de coleta. Antes disso, a tela mostra "coletando".
- Antes/depois compara janelas de mesma duração. Diferenças dentro da variação normal aparecem como "sem mudança perceptível".
- Possível vazamento: memória privada com tendência de alta contínua por pelo menos 2 h (inclinação e ajuste da regressão exibidos).
- Upgrades (RAM, SSD) só são sugeridos quando as métricas sustentam, com a evidência ao lado.

## 7. Otimizações e desfazer

| Ação | Admin | Desfazer |
|---|---|---|
| Encerrar processo (primeiro pede para fechar; forçar exige nova confirmação) | Só para processos de outro usuário ou elevados | **Não.** No máximo reabrir; dados não salvos se perdem |
| Desativar item de inicialização | HKLM e pasta comum: sim | Sim |
| Desativar tarefa agendada | Conforme a tarefa | Sim |
| Alterar tipo de início de serviço (somente lista permitida) | Sim | Sim |
| Mudar plano de energia | Normalmente não | Sim |
| Limpar temporários | Só os do sistema | **Não.** Confirmação própria |

Fluxo: propor → mostrar valor atual e novo, risco e efeito → simular (opcional) → aprovar item a item → criar ponto de restauração quando relevante → salvar estado → aplicar → verificar → registrar → comparar.

Na limpeza de temporários: lista prévia com tamanho, somente arquivos com mais de 7 dias, ignorar arquivos em uso e não seguir junções ou links simbólicos.

Não haverá limpador de registro nem "liberação" de RAM.

## 8. Fases

| Fase | Entrega | Critério de pronto |
|---|---|---|
| (a) Monitoramento | Listas, métricas, grade, detalhes, assinatura, histórico, coleta elevada opcional | Valores conferidos com o Gerenciador de Tarefas e o Monitor de Recursos; meta de consumo medida |
| (b) Classificação | Motor de regras, base inicial, editor, ignorados | Testes das regras invioláveis (críticos, desconhecido, nome isolado) |
| (c) Notas | Notas, detalhamento, melhorias | Cada nota reproduzível a partir das métricas exibidas |
| (d) Otimizações | Simulação, aprovação, execução, desfazer, antes/depois | Aplicar e desfazer em VM, comparando o estado antes e depois |
| (e) Instalador | MSI, atalhos, atualização por cima, desinstalação | Instalar, atualizar e remover em VM limpa do Windows 10 e do 11 |

Cada fase inclui testes e instruções de compilação e execução. Dados simulados existem apenas nos testes, nunca na interface.

**Ambiente de testes:** VMs com Windows 10 22H2 e Windows 11, com snapshot antes de testar otimizações. GPU, temperatura e consumo em repouso também precisam de teste em máquina física.

**Limitação do ambiente de desenvolvimento:** a sessão em que este plano foi escrito roda em Linux e não tem o SDK do .NET instalado. Nela é possível escrever código e, após instalar o SDK, testar a parte sem dependência do Windows. Não é possível executar a interface, testar APIs do Windows nem gerar o MSI. Proposta: repositório no GitHub com GitHub Actions em Windows para compilar, testar e gerar o MSI (os executores são Windows Server, então não substituem o teste no Windows 10/11), e você executa nas suas VMs.

## 9. Limitações das APIs do Windows

| Tema | Limitação | Como o app trata |
|---|---|---|
| Rede por processo | Precisa de ETW com privilégio de administrador | "Não disponível" até ativar as métricas detalhadas |
| Disco por processo | Sem admin há só a E/S total do processo, que não equivale a disco físico | Coluna rotulada "E/S"; "Disco" apenas com ETW |
| GPU | Contadores exigem driver WDDM 2.0 ou superior; VMs costumam não ter | "Não disponível" |
| Temperatura | Não há API geral confiável. CPU normalmente exige driver de terceiros | GPU e disco quando o driver informar; CPU "não disponível" |
| Processos protegidos | Mesmo com admin, alguns não podem ser abertos ou encerrados | Mostra o que houver e bloqueia ações |
| svchost | O consumo é do processo, não de cada serviço agrupado | Lista os serviços sem dividir o consumo |
| Assinatura | Muitos arquivos do Windows são assinados por catálogo; revogação não é consultada offline | Verifica os dois formatos e informa que a revogação não foi checada |
| Inicialização | Desativação usa as chaves `StartupApproved`, sem documentação oficial; apps da Store não podem ser alterados por outro app | Testes por versão; para Store, abre as Configurações do Windows |
| Inicialização (cobertura) | Não cobre todos os pontos de autoexecução (extensões de shell, drivers etc.) | Informa o escopo na tela |
| Duração do boot | O log de diagnóstico exige admin e nem todo boot é registrado | "Não disponível" quando ausente |
| Tarefas e serviços | Sem admin, parte fica invisível ou sem detalhes | Indica que a lista é parcial |
| Ponto de restauração | Exige admin, pode estar desativado e o Windows limita a frequência (24 h por padrão) | Confirma se foi mesmo criado; se não, avisa e pede nova decisão. Não muda a configuração sem aprovação |
| Contadores em pt-BR | Nomes dos contadores são traduzidos | Usa as funções que aceitam nomes em inglês |
| Descrições | Offline, só há texto em linguagem simples para o que está na base | Para os demais, mostra a descrição do arquivo, identificada como informada pelo fabricante |

## 10. Riscos

| Risco | Efeito | Mitigação |
|---|---|---|
| Recomendação errada | Perda de dados ou instabilidade | Regras conservadoras, bloqueios no código, simulação, desfazer |
| Processo elevado explorado por outro programa | Escalada de privilégio | Lista fechada de ações, ACL no pipe, verificação do cliente, sem caminhos livres |
| Limpeza seguindo um link | Apagar arquivos indevidos | Não seguir junções ou links; validar o caminho final |
| Antivírus ou SmartScreen alertando sobre o app | Instalação bloqueada | Assinar o código, se houver certificado |
| App pesado | Descumpre a meta | Medição contínua, cache, amostragem adaptativa |
| Máquina corporativa | Violar política de TI | Detectar gerenciamento, proteger agentes, avisar o usuário |
| Base de conhecimento incompleta | Muitos "desconhecidos" no início | É o comportamento seguro; a base cresce e é editável |
| Windows 10 sem suporte desde 14/10/2025 | Testes e suporte do .NET limitados a instalações ainda atendidas (ESU ou LTSC) | Testar no 22H2 e informar a ressalva |
| Atualizações do Windows | Mudança em comportamento não documentado | Testes por versão e falha segura |

## 11. Perguntas

Cada uma tem um padrão sugerido. Se concordar com todos, basta responder "aprovado".

1. **Uso:** é só para você ou será distribuído ou vendido? A máquina é pessoal ou corporativa (domínio, Intune)? *Padrão: uso pessoal, máquina pessoal.*
2. **Histórico com o app fechado:** o app deve iniciar com o Windows, na bandeja? *Padrão: opção desligada por padrão, oferecida na primeira execução.*
3. **Rede e disco por processo:** elevar quando você pedir, ou instalar um serviço que coleta sempre (histórico completo, mas com um componente privilegiado permanente)? *Padrão: sob demanda.*
4. **Temperatura:** aceita "não disponível" para CPU, sem driver de terceiros? *Padrão: sim.*
5. **WiX:** a versão 7 exige aceitar o EULA da taxa de manutenção (OSMF), mesmo para quem é isento; a taxa se aplica a quem usa em atividade que gera receita e fatura ao menos US$ 10 mil por ano ([documentação](https://docs.firegiant.com/wix/osmf/)). O aceite é seu. Você aceita, ou prefere o WiX 5, anterior à taxa, porém mais antigo? *Padrão: WiX 7, se você aceitar.*
6. **Assinatura de código:** você tem certificado? Sem ele, o Windows mostrará alertas na instalação. *Padrão: seguir sem assinatura por enquanto.*
7. **Desenvolvimento:** pode criar ou indicar um repositório no GitHub? Você tem VMs com Windows 10 e 11? *Padrão: repositório privado com GitHub Actions.*
8. **Nome do aplicativo:** tem preferência? *Padrão: PainelPC.*
