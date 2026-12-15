# Progresso

## Concluído

### Etapa 1 (parcial): estrutura e menu principal (14/12/2026)

- Projeto Unity 6000.3.30f1 com URP e Input System.
- Menu principal animado, com arte gerada por código (céu, montanhas, núcleo de energia, faíscas e raios).
- Opções: Jogar, Selecionar personagem, Melhorias permanentes, Personagens desbloqueados,
  Coleção de transformações, Configurações e Sair.
- Geração do executável em `Build/AuraSurvivors.exe`.

Testado no executável (1600x900): o clique abre cada tela, **Voltar** fecha e **Sair** encerra o jogo,
sem erros. A navegação por teclado e gamepad está implementada, mas ainda não foi testada.

## Ainda não existe

As telas internas do menu mostram apenas um aviso "em construção".

## Próximos passos

1. Etapa 1: cena de jogo, câmera isométrica e movimentação.
2. Etapa 2: primeiro personagem, com modelo, animações e vida.
3. Etapa 3: inimigos, ataques automáticos, experiência e melhorias.
4. Etapa 4: transformações.
5. Etapa 5: maestria, desbloqueios e salvamento.
6. Etapa 6: personagens, habilidades, mapas e chefes.
7. Etapa 7: menus completos, efeitos, áudio e otimização.

## Teste automático do executável

```powershell
./Build/AuraSurvivors.exe -autoteste "$PWD/Logs/teste"
```

Grava `relatorio.txt` e capturas de tela na pasta indicada.
