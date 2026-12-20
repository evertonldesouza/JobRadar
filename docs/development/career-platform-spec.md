# Especificação: perfil, matching e jornada de candidatura

## Objetivo

Ajudar uma pessoa a sair do currículo ou de um perfil preenchido até oportunidades relevantes e candidaturas acompanháveis, mantendo-a no controle do conteúdo enviado.

## Primeira fatia (MVP)

1. Usuário autenticado cria/edita preferências de cargo, competências, localidade e modalidade.
2. Usuário cola texto ou fornece TXT/Markdown de currículo; sistema sugere competências/cargos conhecidos, não guarda o texto bruto, e permite revisão.
3. Recomendações mostram pontuação e motivos verificáveis usando campos de vaga disponíveis; compatibilidade é sinalização, não promessa de contratação.
4. Usuário pode iniciar acompanhamento para uma vaga e atualizar status/notas. Criar esse registro nunca significa que candidatura externa foi enviada.
5. Dados do perfil e das candidaturas são privados por usuário e podem ser modificados; vagas sugeridas vêm da base pública do JobRadar.

## Critérios de aceitação

- Rotas sem JWT retornam 401 e uma conta não lê nem altera dados de outra.
- Perfil salvo é devolvido de forma consistente, listas são limitadas e valores de modalidade/tipo de contrato são normalizados.
- Texto vazio ou acima do limite é rejeitado; a resposta da análise não ecoa o currículo nem o salva integralmente.
- Candidatura só pode referenciar vaga existente; estado inválido é rejeitado; `applied` só acontece por atualização explícita do usuário.
- Ranking é determinístico para o mesmo perfil/conjunto de vagas, limita quantidade e apresenta as correspondências que contribuíram para a pontuação.
- UI evita inserir conteúdo vindo da API como HTML executável e tem estados sem login, vazio e erro.

## Limites assumidos do MVP

- TXT/Markdown e texto colado somente; PDF/DOCX requerem extração separada com testes de arquivos reais e proteção contra arquivos maliciosos.
- Matching inicial por palavras/competências conhecidas; não é compreensão semântica nem utiliza LLM.
- O MVP não preenche nem envia formulários de ATS. Candidaturas assistidas/automáticas são outra fase e exigem adaptadores, consentimento por envio, confirmação de resultado e testes por provedor.
- Não há conversão cambial para filtrar salário mínimo; preferências salariais não devem ser tratadas como comparáveis entre moedas sem taxa/dia explícitos.

## Riscos e requisitos transversais

- Currículos contêm dados pessoais sensíveis: minimização, autorização, retenção e exclusão devem ser explícitas.
- Texto de vaga e currículo é entrada não confiável; não interpretar como instruções de sistema nem renderizar como HTML.
- Índice de compatibilidade precisa ser explicável e não apresentar inferência como fato. Campos ausentes não devem contar como incompatibilidade certa.
- A persistência nova requer migration relacional e testes de isolamento/autorização com banco relacional antes de produção.
