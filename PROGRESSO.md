# Progresso

## Concluído (14/12/2026)

### Menu principal

- Projeto Unity 6000.3.30f1 com URP e Input System.
- Menu animado, com arte gerada por código, e executável em `Build/AuraSurvivors.exe`.

### Personagens: Kael e Vargo

- Modelos, esqueletos e animações gerados por `Tools/blender/criar_personagens.py`.
- Tela de seleção com prévia 3D, atributos, transformações, habilidades e escolha salva.

### Mapa: Vale da Brasa

- Cenário gerado por `Tools/blender/criar_cenario.py` e montado por `MapBuilder.cs`.
- Arena de 55 m de raio com vegetação, vulcão ao fundo, sombras, névoa e vento.
- Física: gravidade, pulo, encostas, troncos e rochas sólidos, pedregulhos empurráveis.
- Câmera atrás do personagem, girando junto; abre um "furo" nas copas que ficarem na frente.

### Combate

- Três inimigos originais (Cinzento, Rastejante e Golem) em ondas crescentes, até 220 vivos.
- Três golpes automáticos por personagem, com cinco níveis cada. O golpe inicial é uma orbe de
  energia: a do Trovão (Kael, veloz, solta arcos) e a de Magma (Vargo, lenta, estouro grande);
  saem duas no nível 3 e três no nível 5.
- Vida, dano por contato (pular por cima evita), cristais de experiência, escolha entre três
  melhorias ao subir de nível e tela de derrota com recomeço.

### Transformação (parcial)

- `T` percorre as quatro formas: aura crescente e +25% de dano por forma.
- Só na última forma o chão racha onde o personagem pisa, ao despertar e ao cair de um pulo.
- A última forma também desperta o vulcão: céu escuro, cratera jorrando, bombas de lava que
  deixam poças ardendo, tremor e ronco. É só cenário: a lava não causa dano.
- Todas as formas estão liberadas para teste, sem exigir maestria; o visual do corpo não muda.

### Som

- Efeitos, ambiente e duas músicas originais, sintetizados por `Tools/audio/criar_sons.py`.
- Cada personagem tem voz e som próprios para passos, pulo, queda, golpes, orbe, dano, morte,
  transformação, aura e seleção (`Tools/audio/criar_vozes.py`). As vozes são gravações de uma
  pessoa, do "Warrior Voice Pack" de John Carroll (CC0), mais agudas no Kael e mais graves no
  Vargo, tocadas abaixo dos efeitos.
- Botão de ligar e desligar o som na pausa.

## Testado

Teste automático no executável (1600x900, janela ampliada durante parte dos testes):
116 verificações, 0 falhas, 0 erros, 144 fps (limite do V-Sync) inclusive com cerca de 140
inimigos na tela.

Ainda não testado: uma partida longa jogada de verdade (o equilíbrio é um primeiro palpite),
gamepad, navegação do menu por teclado, andar com Shift, roda do mouse e o som ouvido por
uma pessoa (o teste só confere que toca).

## Ainda não existe

- Chefes, inimigos de elite e mais mapas.
- Maestria permanente, desbloqueios e salvamento de progresso.
- Aparência própria de cada transformação e animação de pulo.
- Telas de melhorias permanentes, desbloqueados, coleção e configurações ("em construção").
- Controle de volume.

## Próximos passos

1. Ajustar o equilíbrio do combate depois de jogar.
2. Etapa 4: aparência de cada transformação.
3. Etapa 5: maestria, desbloqueios e salvamento.
4. Etapa 6: chefes, mais personagens, habilidades e mapas.
5. Etapa 7: menus completos, efeitos, volume e otimização.

## Teste automático do executável

```powershell
./Build/AuraSurvivors.exe -autoteste "$PWD/Logs/teste"
```

Grava `relatorio.txt` e capturas de tela na pasta indicada, sem som e ignorando o teclado e o
mouse de verdade. A escolha de personagem do jogador é restaurada ao final.
