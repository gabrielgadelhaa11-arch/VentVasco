# VentVasco

Mod de Among Us (BepInEx IL2CPP) feito pra versão **2026.9.29**: **quem entrar no duto vai de vasco** (morre).

Ideia do inscrito **Tutuzin**, feito na série "Claude faz mods dos inscritos".

## Como funciona

- Só o **host** precisa ter o mod: ele detecta que alguém entrou no duto e mata a pessoa.
- Não mata durante reunião, no lobby nem em quem já morreu.
- Config (`BepInEx/config/ventvasco.cfg`, criado ao abrir o jogo):
  - `Ativado` = liga/desliga
  - `ImpostorTambem` = se `false`, o impostor usa duto de boa

## Instalar

1. Instala o BepInEx 6 (IL2CPP) no Among Us 2026.9.29 e abre o jogo uma vez.
2. Joga o `VentVasco.dll` em `BepInEx/plugins` (pega no artifact do Actions ou compila).
3. Cria sala e entra no duto. Tchau.

## Compilar

Precisa do .NET SDK 6 ou mais novo. As libs do jogo e o BepInEx vêm por NuGet
(feed do BepInEx, configurado no `nuget.config`), não precisa ter o jogo instalado.

```
dotnet build -c Release
```

A DLL sai em `bin/Release/net6.0/VentVasco.dll`. Se quiser que ela já vá pra pasta de plugins:

```
dotnet build -c Release -p:AmongUs="C:\caminho\do\Among Us"
```

## GitHub Actions

O `.github/workflows/build.yml` compila a cada push na `main` e salva a DLL como artifact
(aba **Actions** > último run > **VentVasco**).

## Se der erro

- **Erro de compilação em `Vent.EnterVent`, `Role.IsImpostor` ou `GameStates`**: o nome mudou
  nessa versão do jogo. Abre uma issue com o erro.
- **Não mata**: olha o `BepInEx/LogOutput.log`; "Metodo de matar nao achado" indica que a
  assinatura do kill mudou.
