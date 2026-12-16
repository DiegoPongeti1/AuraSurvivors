# Progresso

## Concluído (15/12/2026)

### Menu principal

- Projeto Unity 6000.3.30f1 com URP e Input System.
- Menu animado, com arte gerada por código, e executável em `Build/AuraSurvivors.exe`.

### Personagens: Kael e Vargo

- Modelos, esqueletos e animações gerados por `Tools/blender/criar_personagens.py`.
- Tela de seleção com prévia 3D, atributos, transformações, habilidades e escolha salva.

### Personagem: Bonk

- Lutador mirim feito a partir de uma arte fornecida: rosto pintado, cabelo em mechas, faixa com
  placa, colete, faixa na cintura, ataduras, bastão nas costas, orbe na mão e joinha.
- Acabamento mais fino que o de Kael e Vargo: textura, sombra pintada nas dobras, brilho e
  contorno liso (`Tools/blender/bonk.py`, `malha.py` e `Toon.shader`).
- Três golpes próprios: Orbe Dourada (quica entre inimigos), Giro do Bastão (empurra em volta) e
  Faísca Azul (raio que salta de um inimigo a outro).
- Voz e sons próprios, mais agudos.
- `previa_toon.py` gera imagens do modelo no Blender, parecidas com o visual do jogo.

### Mapa: Vale da Brasa

- Cenário gerado por `Tools/blender/criar_cenario.py` e montado por `MapBuilder.cs`.
- Arena de 105 m de raio (era 55) com vegetação, vulcão ao fundo, sombras, névoa e vento.
- Oito lugares com nome, ligados por trilhas e anunciados na tela: Círculo das Runas, Ruínas do
  Templo, Lago Sereno, Bosque Dourado, Campo de Cristais, Cabeça do Guardião, Terra Queimada e
  Árvore Anciã.
- Lago raso: jogador e inimigos andam mais devagar dentro dele, com respingos e som próprio.
- A vegetação é unida em malhas quando o mapa carrega (antes era um arquivo de 22 MB).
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
  pessoa, do "Warrior Voice Pack" de John Carroll (CC0), mais agudas no Kael e no Bonk e mais
  graves no Vargo, tocadas abaixo dos efeitos.
- Botão de ligar e desligar o som na pausa.

### Configurações (menu principal e pausa)

- Vídeo: janela ou tela cheia, resolução, V-Sync, limite de FPS, sombras, suavização de
  bordas, quantidade de vegetação e contador de FPS.
- Áudio: ligar o som e volumes geral, da música, dos efeitos/ambiente e das vozes.
- Controles: sensibilidade ao virar, tremor da câmera e lista das teclas (sem troca de teclas).
- Vale na hora, fica salvo no computador e tem "Restaurar padrão".

## Testado

Teste automático no executável (1600x900, janela ampliada durante parte dos testes):
171 verificações, 0 falhas, 0 erros, incluindo os três personagens. 144 fps (limite do V-Sync)
no menu, nos oito lugares do mapa e com 135 a 186 inimigos na tela.

Ainda não testado: uma partida longa jogada de verdade (o equilíbrio é um primeiro palpite),
gamepad, navegação do menu principal por teclado, andar com Shift, roda do mouse, trocar para
tela cheia ou outra resolução, 1440p e o som ouvido por uma pessoa (o teste só confere que
toca e que os volumes mudam).

## Ainda não existe

- Chefes, inimigos de elite e mais mapas.
- Maestria permanente, desbloqueios e salvamento de progresso.
- Aparência própria de cada transformação e animação de pulo.
- Telas de melhorias permanentes, desbloqueados e coleção ("em construção").
- Troca das teclas de controle.

## Próximos passos

1. Ajustar o equilíbrio do combate depois de jogar.
2. Etapa 4: aparência de cada transformação.
3. Etapa 5: maestria, desbloqueios e salvamento.
4. Etapa 6: chefes, mais personagens, habilidades e mapas.
5. Etapa 7: menus restantes, efeitos e otimização.

## Teste automático do executável

```powershell
./Build/AuraSurvivors.exe -autoteste "$PWD/Logs/teste"
```

Grava `relatorio.txt` e capturas de tela na pasta indicada, sem som e ignorando o teclado e o
mouse de verdade. A escolha de personagem do jogador é restaurada ao final.
