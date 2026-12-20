# Fluxo de desenvolvimento assistido por agentes

O JobRadar adota os princípios do [Superpowers](https://github.com/obra/superpowers): entender o problema antes do código, desenhar a solução para mudanças relevantes, trabalhar em ciclos de teste primeiro e declarar apenas verificações realmente executadas. Este documento é a adaptação do projeto; não instala plugins nem pressupõe um agente específico.

## 1. Entender e especificar

Para uma mudança de comportamento, registrar antes da implementação:

- problema observado e resultado esperado, em termos de quem usa;
- critérios de aceitação observáveis, incluindo erros e limites;
- dados envolvidos, permissões e efeitos colaterais;
- o que fica explicitamente fora do escopo.

Para mudanças pequenas e isoladas, uma especificação curta no PR basta. Para trabalho que cruza camadas, dados ou fluxos de usuário, salvar a especificação e o plano em `docs/development/` antes de codificar. Dividir projetos independentes em entregas que possam ser testadas separadamente.

## 2. Planejar mudanças multi-arquivo

O plano lista arquivos/camadas, interfaces, ordem, migrações e comandos de verificação. Cada tarefa tem um resultado testável; não usar tarefas vagas como “tratar casos extremos”. Seguir os limites existentes: Domain contém invariantes; Application contém casos de uso e coordenação; Infrastructure contém persistência/integrações; API é a borda HTTP; `docs/` contém o frontend estático.

## 3. TDD: vermelho, verde, refatorar

Para cada comportamento novo ou corrigido:

1. Escrever um teste de comportamento que falharia sem a mudança.
2. Executar o teste e observar a falha esperada. Erro de compilação/configuração não conta como falha comportamental.
3. Implementar o mínimo para passar.
4. Executar novamente o teste e observar o sucesso.
5. Refatorar somente com a suíte verde; repetir a suíte relevante após a refatoração.

Testes devem verificar resultados observáveis, não apenas chamadas a mocks. Use testes de integração quando a garantia depender de rotas, autenticação, EF/migrations, serialização ou interação entre camadas. Não declarar TDD concluído se a etapa vermelha não foi observada. Se o ambiente não permitir executar .NET localmente, a CI deve ser usada para validar a mudança e o relatório deve dizer isso claramente.

## 4. Verificar antes de declarar concluído

Executar no mínimo:

```bash
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release --verbosity normal
node --check docs/script.js
node --check docs/job.js
node --check docs/salaries.js
node --check docs/career.js
```

Para alterações de migrations ou persistência, incluir teste de integração com o provider apropriado e confirmar que o schema pode ser aplicado. Para fluxos de interface, validar os estados autenticado/não autenticado, loading, vazio e erro; verificar navegação por teclado e inserir texto da API apenas via APIs seguras do DOM (`textContent`, não `innerHTML`). Para automação externa, provar o resultado no ambiente alvo; uma resposta HTTP ou um registro local, por si só, não prova que uma candidatura foi enviada.

A CI obrigatória é o build/teste Release e o build Docker. Uma etapa com `continue-on-error`, step mascarado ou workflow sem job não é validação verde. Em falha, reportar nome do teste/step e causa conhecida; não omitir falhas não relacionadas.

## 5. Relatório honesto

No resumo da entrega, separar:

- **Implementado** — mudanças efetivamente presentes;
- **Verificado** — comandos executados e resultado observado;
- **Não verificado / pendente** — limitações reais, por exemplo SDK ausente, CI ainda rodando, integração externa ou deploy não confirmado.

Não usar “funciona”, “testado” ou “pronto para produção” com base apenas em inspeção, sintaxe ou código compilável. Não afirmar teste vermelho/verde sem ter visto ambos.

## Segurança e escopo

- Não persistir currículo integral nem enviar dados a terceiros sem consentimento e finalidade clara.
- Uma candidatura só pode ser marcada como enviada após confirmação observável; criar um registro local não submete formulário.
- Não introduzir dependências ou automações externas sem justificar manutenção, privacidade e termos de uso.
- Não enfraquecer CI para obter um resultado verde. Mudanças de workflow devem ser revisadas como parte do produto.
