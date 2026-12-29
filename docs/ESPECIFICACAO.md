# Especificação

Atue como arquiteto de software e desenvolvedor sênior especialista em Windows. Crie um aplicativo desktop local para Windows 10/11 (64 bits), em português do Brasil, com instalador .msi, para monitorar o consumo de recursos, explicar o que está rodando e otimizar a máquina com a minha autorização.

## Stack

C# com .NET 10, interface WPF ou WinUI 3, SQLite para histórico e WiX Toolset para o MSI. Tudo deve funcionar offline, sem telemetria. Se sugerir outra stack, justifique antes.

## 1. Monitoramento

- Listar processos, serviços, programas de inicialização e tarefas agendadas.
- Mostrar, em tempo real, CPU, RAM, disco, rede e GPU por processo, além do total da máquina.
- Permitir ordenar por qualquer coluna, filtrar, pesquisar e agrupar processos do mesmo aplicativo.
- Mostrar nome, descrição em linguagem simples, fabricante, caminho do executável, assinatura digital, processo pai e serviços hospedados (inclusive no svchost).
- Guardar histórico para identificar consumo constante, picos e possíveis vazamentos de memória.

## 2. Análise e recomendação

Ao lado de cada item, mostrar:

- Categoria: essencial do Windows, segurança, driver/hardware, aplicativo do usuário, dispensável em segundo plano ou desconhecido.
- Recomendação: "Não fechar", "Pode fechar", "Avaliar" ou "Investigar".
- O motivo, o que acontece se for fechado e o nível de confiança.

Regras:

- Classificar com base em caminho, assinatura, fabricante, tipo de serviço, dependências e uma base de conhecimento local e editável. Nunca apenas pelo nome.
- Item desconhecido nunca recebe "Pode fechar".
- Bloquear o encerramento de processos críticos (System, csrss, wininit, winlogon, smss, services, lsass etc.).
- Não desativar antivírus, firewall, atualizações nem agentes de gerenciamento corporativo.
- Sinalizar suspeitas (sem assinatura, rodando em pasta temporária, nome imitando o do Windows), sem afirmar que é malware.

## 3. Notas de desempenho e fluidez

- Dar nota de 0 a 100 para CPU, memória, disco, GPU, inicialização, processos em segundo plano, temperatura (quando houver sensor), espaço livre e fluidez/responsividade, além de uma nota geral.
- Mostrar a fórmula, as métricas medidas, o período de coleta e o que derrubou cada nota.
- Se um dado não puder ser medido, exibir "não disponível" em vez de estimar.
- Listar melhorias por impacto, risco e esforço, incluindo upgrades de hardware quando for o caso.
- Comparar o antes e o depois de cada otimização.

## 4. Otimizações

- Exemplos: encerrar processos, desativar itens de inicialização, ajustar serviços não essenciais, limpar arquivos temporários e mudar o plano de energia.
- Nada é aplicado sem eu aprovar. Antes, mostrar exatamente o que será alterado e o risco.
- Permitir aprovar item por item, ter um modo de simulação e manter uma lista de "sempre ignorar".
- Salvar o estado anterior, criar ponto de restauração antes de mudanças relevantes, registrar tudo em log e oferecer "Desfazer".
- Arquivos apagados não voltam com ponto de restauração: avisar e pedir confirmação.
- Não usar "limpadores de registro" nem truques de liberação forçada de RAM.
- Rodar sem privilégios de administrador e pedir elevação só quando necessário.

## Forma de trabalho

1. Antes de programar, apresente a arquitetura, as telas, o modelo de dados, os riscos e as limitações das APIs do Windows. Espere minha aprovação.
2. Desenvolva em fases: (a) monitoramento, (b) classificação, (c) notas, (d) otimizações com desfazer, (e) instalador.
3. Em cada fase, entregue código funcional, testes e instruções para compilar e executar. Teste as otimizações primeiro em máquina virtual.
4. Não use dados falsos na interface. O próprio app deve consumir pouco: meta de menos de 2% de CPU e 200 MB de RAM em repouso.

Nesta etapa, não programe. Salve esta especificação em docs/ESPECIFICACAO.md e crie docs/PLANO.md com arquitetura, telas, modelo de dados, fases, riscos e limitações. Faça as perguntas que precisar e espere minha aprovação.
