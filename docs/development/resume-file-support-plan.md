# Suporte a PDF/DOCX no perfil — plano de implementação

> Plano adaptado dos princípios do Superpowers. Implementar cada tarefa com teste de comportamento primeiro, observar a falha correta, depois código mínimo e suíte verde.

**Objetivo:** permitir importar currículo PDF, DOCX, TXT ou Markdown, extrair texto para análise transitória e nunca persistir o documento ou o texto completo.

**Arquitetura:** extração isolada em serviço de Infrastructure; controller valida extensão/tamanho e envia o texto extraído ao mesmo analisador de competências; UI envia multipart e mostra sugestões para revisão. O armazenamento permanece apenas no perfil estruturado.

**Stack:** .NET 10, UglyToad.PdfPig, System.IO.Compression/XML seguro, xUnit, ASP.NET Core.

**Spec:** `docs/development/career-platform-spec.md`.

## Restrições globais

- Máximo de 5 MiB por arquivo.
- Extensões suportadas: `.pdf`, `.docx`, `.txt`, `.md`; validação também deve rejeitar conteúdo incompatível/malformado.
- Texto extraído é efêmero e não é salvo em logs/respostas.
- XML DOCX processado com DTD proibido e sem resolver externo; entradas ZIP não podem exceder o limite de expansão.
- Falha de extração retorna erro compreensível sem expor stack trace/conteúdo do documento.

## Revisão de falhas prováveis

- PDF digitalizado/sem camada de texto → informar que não foi possível extrair texto (OCR fora desta etapa).
- PDF/DOCX corrompido ou criptografado → erro controlado, nunca 500 sem contexto.
- Extensão que não corresponde ao conteúdo → rejeitar.
- ZIP bomb ou XML com DTD → abortar dentro dos limites.
- Arquivo maior que 5 MiB → 413/400 definido e testado.

## Tarefas

### 1. Contrato e testes do extrator

**Arquivos:** `src/JobRadar.Application/Abstractions/IResumeTextExtractor.cs`, `src/JobRadar.Tests/Infrastructure/ResumeTextExtractorTests.cs`, fixture PDF de teste pequena se necessária.

- [ ] Criar testes para TXT UTF-8, DOCX com parágrafos, PDF com camada textual, formato inválido, arquivo vazio/corrompido e documento acima do limite.
- [ ] Executar testes e observar falha específica do comportamento ainda não implementado; não aceitar erro de compilação como RED válido.

### 2. Implementação mínima por formato

**Arquivos:** `src/JobRadar.Infrastructure/Services/ResumeTextExtractor.cs`, `src/JobRadar.Infrastructure/DependencyInjection.cs`, `src/JobRadar.Infrastructure/JobRadar.Infrastructure.csproj`.

- [ ] Implementar os formatos e validação de assinatura/conteúdo.
- [ ] Rodar os testes focados e observar sucesso; depois a suíte toda.

### 3. Endpoint e interface

**Arquivos:** `src/JobRadar.API/Controllers/CareerController.cs`, `docs/profile.html`, `docs/career.js`, `src/JobRadar.Tests/Integration/CareerApiTests.cs`.

- [ ] Aceitar multipart para os formatos definidos, chamar extração e a análise de competências existente.
- [ ] Escrever primeiro testes de integração para upload autorizado, formato/tamanho rejeitado, perfil atualizado sem eco ou persistência do texto bruto.
- [ ] Conferir CORS, auth, estados de erro e estado de arquivo no frontend.

### 4. Verificação

- [ ] Executar `dotnet test`, `dotnet build -c Release`, `node --check docs/career.js` e CI sem flags que mascarem falha.
- [ ] Inspecionar a migration e o banco: nenhum campo guarda documento ou conteúdo bruto.
