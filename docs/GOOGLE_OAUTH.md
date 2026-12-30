# Configuração de login com Google

O backend usa o middleware Google do ASP.NET Core com `CallbackPath = "/signin-google"`. O callback autorizado no Google Cloud Console é o caminho do backend, não o endereço final do frontend.

## Produção (Render)

No cliente OAuth usado pela variável `Authentication__Google__ClientId`, em **Google Cloud Console → APIs & Services → Credentials → OAuth 2.0 Client IDs → Authorized redirect URIs**, cadastre exatamente:

```text
https://jobradar-api-rgcy.onrender.com/signin-google
```

A URL final do frontend (`https://evertonldesouza.github.io/JobRadar/`) não substitui esse redirect URI. O backend completa o fluxo e então redireciona o usuário ao frontend.

## Desenvolvimento local

Cadastre também, se usar login Google no perfil HTTPS local:

```text
https://localhost:7196/signin-google
```

Os valores precisam corresponder exatamente a esquema, host, porta e caminho. Não inclua query string. O `ClientId` e `ClientSecret` ficam em configuração segura do deploy/User Secrets, nunca no repositório.

## Diagnóstico do erro 400

`redirect_uri_mismatch` significa que o URI enviado pelo middleware não está cadastrado no cliente OAuth selecionado. A requisição da produção foi inspecionada e envia `https://jobradar-api-rgcy.onrender.com/signin-google`. Após salvar a URI no Google Cloud Console, aguarde a propagação e teste novamente. Essa configuração externa não pode ser corrigida apenas com uma alteração de código.
