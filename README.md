# VentVasco

Mod de Among Us (BepInEx IL2CPP) pra versão **2026.9.29**: **quem entrar no duto vai de vasco** (morre).

Ideia do inscrito **Tutuzin**, feito na série "Claude faz mods dos inscritos".

## Como funciona

- Só o **host** precisa ter o mod pra matar. Quem entra no duto morre **1 segundo depois** (configurável),
  e a morte acontece **mesmo se rolar reunião** nesse meio tempo.
- Não mata no lobby nem em quem já morreu.
- Config (`BepInEx/config/ventvasco.cfg`, criado ao abrir o jogo):
  - `Ativado` = liga/desliga
  - `ImpostorTambem` = se `false`, o impostor usa duto de boa
  - `MetodoMorte` = `Impostor` (padrão, mais seguro) ou `Proprio` (método antigo)
  - `AtrasoSegundos` = tempo entre entrar no duto e morrer (padrão 1.0)
  - `SairDoDutoAntes` = tira a pessoa do duto e só então mata (padrão `true`)
  - `Assassino` = `Vitima` (padrão) ou `Impostor`: quem aparece como matador no pacote de morte

## Instalar

1. Instala o BepInEx 6 (IL2CPP, **64 bits**) no Among Us 2026.9.29 e abre o jogo uma vez.
2. Joga o `VentVasco.dll` em `BepInEx/plugins`.
3. Cria sala e entra no duto. Tchau.

## Compilar

```
dotnet build -c Release
```

A DLL sai em `bin/Release/net6.0/VentVasco.dll`. Pra copiar direto pro jogo:

```
dotnet build -c Release -p:AmongUs="C:\caminho\do\Among Us"
```

## Se der erro

- Erro de compilação em algum nome do jogo (`Vent`, `PlayerControl`, `HudManager`...): manda o erro completo.
- Não mata: olha o `BepInEx/LogOutput.log`.

## Se você for kickado

O mod escreve `DESCONEXAO ...` no `BepInEx/LogOutput.log` com o motivo, e `Matando ...` / `Agendado ...` em cada morte. Manda essas linhas.
