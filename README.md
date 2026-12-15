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

## Controles do menu

Mouse, setas ou gamepad para navegar. `Enter` confirma e `Esc` volta.
