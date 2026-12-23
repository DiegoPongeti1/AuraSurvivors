# Aura Survivors (nome provisório)

Jogo de sobrevivência 3D com câmera isométrica, com guerreiros de energia originais,
hordas, chefes, transformações e evolução permanente. Projeto pessoal, offline.

O andamento está em [PROGRESSO.md](PROGRESSO.md).

## Requisitos

- Unity 6000.3.30f1 (Unity 6.3 LTS), com suporte a Windows
- Universal Render Pipeline e Input System (baixados pela própria Unity)

## Como gerar o executável

Pelo Editor: menu **Aura Survivors → Gerar executável**. O resultado fica em `Build/AuraSurvivors.exe`.

Pelo PowerShell (o caminho da Unity está no início do script):

```powershell
./Tools/gerar-jogo.ps1 -Configurar
```

Os modelos em `Assets/Models` e os sons em `Assets/Audio` são gerados pelos scripts de
`Tools/blender` e `Tools/audio` (Blender 5.2) e já estão no repositório; o Blender só é
necessário para alterá-los.

As vozes vêm do [Warrior Voice Pack](https://johncarroll.itch.io/warrior-voice-pack), de John Carroll
(CC0).

## Ferramentas de conferência

Rodam na Unity, sem abrir o jogo (feche o projeto no Editor antes):

```powershell
./Tools/vistoria.ps1 fotos -Filtro "menu,telas,fogo_Kael"
./Tools/vistoria.ps1 equilibrio -Filtro "Kael,Vargo,fogo,1" -Segundos 30
./Tools/unity.ps1 AuraSurvivors.EditorTools.EnemyBuilder.Refresh
```

`fotos` fotografa as telas e o combate; `equilibrio` põe um robô para jogar partidas aceleradas
(personagens, mapa `fogo`/`neve` e modo `0`/`1`/`2`) e anota tempo, nível, abates e dano por golpe. O
último comando leva para os mapas os números dos inimigos, definidos em `EnemyBuilder.cs`.

## Como jogar

Sobreviva o máximo que puder. Os golpes (a começar pela orbe de energia) saem sozinhos; os inimigos
abatidos deixam cristais de experiência, e a cada nível você escolhe uma de três melhorias. No nível 5
cada golpe **desperta** e ganha um efeito próprio.

Os inimigos fortes avisam antes de bater: saia da marca no chão. De tempos em tempos vem um chefe,
que deixa cura e muitos cristais.

**Transformação:** a barra fina abaixo da vida é a aura. Cada forma dá mais dano e gasta a barra mais
depressa; abater inimigos a enche de novo, e quando ela acaba o personagem volta à forma base. Em
**Configurações → Controles**, "Aura infinita" desliga esse gasto.

## Modos

Escolhidos ao clicar em **Jogar**, junto com o mapa. O melhor tempo é guardado por mapa e modo.

| Modo | O que muda |
|---|---|
| Fácil | menos inimigos, golpes mais fracos, mais cura, avisos mais longos |
| Médio | a referência do equilíbrio |
| Difícil | horda maior e mais rápida, o dobro de elites, chefes mais duros, menos cura, avisos curtos |

Os números ficam em [Difficulty.cs](Assets/Scripts/Game/Difficulty.cs).

## Controles

**Menu:** mouse, setas ou gamepad para navegar. `Enter` confirma e `Esc` volta.
Em **Configurações** (também na pausa) dá para ajustar vídeo, volumes, sensibilidade e tremor
da câmera.

**No mapa:**

| Ação | Teclado e mouse | Gamepad |
|---|---|---|
| Frente e ré | `W` / `S` | analógico esquerdo |
| Virar (a câmera acompanha) | `A` / `D` | analógicos |
| Andar devagar | `Shift` | `LB` |
| Pular | `Espaço` | `A` |
| Transformar | `T` | `X` |
| Alternar visão panorâmica/tática | `V` | `Y` |
| Zoom | roda do mouse | |
| Escolher melhoria | `1` `2` `3` ou clique | navegar e `A` |
| Pausar (som e configurações) | `Esc` | `Start` |
