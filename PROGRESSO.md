# Progresso

## Concluído (22/12/2026)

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

- **Três modos** (Fácil, Médio e Difícil), escolhidos junto com o mapa, com melhor tempo guardado
  por mapa e modo. Tudo em `Difficulty.cs`.
- Cinco inimigos por mapa, cada um com um jeito de atacar. Vale da Brasa: Cinzento (contato),
  Rastejante (bote), Cuspidor (bola de lava em arco), Golem (pancada no chão) e o chefe Colosso de
  Basalto. Vale das Neves: Gélido, Rastejante Gélido, Espreitador (atira gelo), Bruto e o chefe
  Demônio de Gelo. Os golpes fortes são avisados por uma marca no chão.
- Elites (maiores, com contorno rosa) e um chefe a cada três minutos, mais forte a cada volta.
- Três golpes automáticos por personagem, com cinco níveis cada; no nível 5 o golpe desperta e
  ganha um efeito próprio.
- Dez atributos entre as melhorias: força, fôlego, alcance, precisão (golpe crítico), pés ligeiros,
  vigor, casca grossa, recuperação, magnetismo e aura plena.
- Cristais de três tamanhos, cura, ímã, números de dano e tela de derrota com o dano de cada golpe.
- O equilíbrio foi medido com um robô (`Tools/vistoria.ps1 equilibrio`) nos três modos.

### Imagem e interface

- Pós-processamento (brilho, tons e vinheta por mapa), que antes não funcionava porque faltavam os
  recursos no renderizador; sombra no chão sob cada inimigo; raios com brilho de verdade.
- Inimigos entre a câmera e o personagem ficam vazados, para não tapar a visão.
- Painel de combate refeito: vida, aura, golpes com recarga, atributos, relógio, modo e barra do
  chefe. Cartas de melhoria com ícones desenhados por código (`UiIcons.cs`).
- Menu com o personagem escolhido em destaque e tela "Prepare a partida" com modos e fotos dos mapas.

### Transformação (parcial)

- `T` percorre as quatro formas: aura crescente e +25% de dano por forma.
- A forma gasta a barra de aura (quanto mais alta, mais depressa); abates a enchem e, vazia, o
  personagem volta à base. "Aura infinita", nas configurações, desliga o gasto para testes.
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
  bordas, quantidade de vegetação, brilho e cores de cinema, números de dano e contador de FPS.
- Áudio: ligar o som e volumes geral, da música, dos efeitos/ambiente e das vozes.
- Controles: sensibilidade ao virar, tremor da câmera, aura infinita e lista das teclas (sem troca
  de teclas).
- Vale na hora, fica salvo no computador e tem "Restaurar padrão".

## Testado

Teste automático no executável (1600x900): 247 verificações, 0 falhas, 0 erros, incluindo os quatro
personagens, os dois mapas, os três modos, a barra de aura e os dois chefes. 144 fps (limite do
V-Sync) no menu e nos dois mapas; entre 121 e 144 fps com 118 a 156 inimigos na tela.

Partidas do robô (tempo de reação de uma pessoa, poucas partidas por caso, muita sorte envolvida):
no Fácil passa dos 5 minutos com todos; no Médio, metade caiu entre 2,5 e 4 minutos e o resto seguia
vivo quando a medição parou, perto dos 5; no Difícil cai entre 2 e 5 minutos.

Ainda não testado: uma partida longa jogada por uma pessoa (o equilíbrio foi medido só com o robô),
gamepad, navegação do menu principal por teclado, andar com Shift, roda do mouse, trocar para
tela cheia ou outra resolução, 1440p e o som ouvido por uma pessoa (o teste só confere que
toca e que os volumes mudam).

## Ainda não existe

- Mais mapas além do Vale da Brasa e do Vale das Neves.
- Maestria permanente, desbloqueios e salvamento de progresso.
- Aparência própria de cada transformação e animação de pulo.
- Telas de melhorias permanentes, desbloqueados e coleção ("em construção").
- Troca das teclas de controle.

## Próximos passos

1. Afinar o equilíbrio dos três modos depois de jogar.
2. Etapa 4: aparência de cada transformação.
3. Etapa 5: maestria, desbloqueios e salvamento.
4. Etapa 6: mais personagens, habilidades e mapas.
5. Etapa 7: menus restantes, efeitos e otimização.

## Teste automático do executável

```powershell
./Build/AuraSurvivors.exe -autoteste "$PWD/Logs/teste"
```

Grava `relatorio.txt` e capturas de tela na pasta indicada, sem som e ignorando o teclado e o
mouse de verdade. A escolha de personagem do jogador é restaurada ao final.
