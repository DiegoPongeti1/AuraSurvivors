using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Teste do executável, ativado só por "-autoteste &lt;pasta&gt;": captura telas,
    /// clica em cada botão com um mouse simulado e termina pelo botão SAIR.
    /// </summary>
    public sealed class MenuSelfTest : MonoBehaviour
    {
        private string _folder;
        private int _failures;
        private int _errors;

        public static bool Requested => Folder() != null;

        private static string Folder()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-autoteste");
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        public void Run(MainMenu menu)
        {
            _folder = Folder();
            Directory.CreateDirectory(_folder);
            File.Delete(ReportPath);
            Application.logMessageReceived += CountErrors;
            Application.quitting += () => Log("o jogo encerrou");
            // O teste precisa funcionar mesmo com a janela sem foco.
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            StartCoroutine(Script(menu));
        }

        private string ReportPath => Path.Combine(_folder, "relatorio.txt");

        private void Log(string line) => File.AppendAllText(ReportPath, line + Environment.NewLine);

        private void CountErrors(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            _errors++;
            Log("ERRO: " + message);
        }

        private IEnumerator Script(MainMenu menu)
        {
            yield return new WaitForSecondsRealtime(2.5f);
            Log($"tela {Screen.width}x{Screen.height}, {1f / Time.smoothDeltaTime:0} fps");
            yield return Capture("menu.png");

            Mouse mouse = InputSystem.AddDevice<Mouse>("MouseDeTeste");
            for (int i = 0; i < menu.Buttons.Count - 1; i++)
            {
                Button button = menu.Buttons[i];
                yield return Click(mouse, button);
                Check(menu.PanelOpen, "clique abre " + button.name);
                if (i == 0)
                {
                    yield return new WaitForSecondsRealtime(0.4f);
                    yield return Capture("painel.png");
                }
                yield return Click(mouse, menu.BackButton);
                Check(!menu.PanelOpen, "clique em VOLTAR fecha " + button.name);
            }

            Log($"resultado: {_failures} falha(s), {_errors} erro(s)");
            Log("clicando em SAIR");
            yield return Click(mouse, menu.Buttons[menu.Buttons.Count - 1]);

            // Só chega aqui se SAIR não funcionar.
            yield return new WaitForSecondsRealtime(3f);
            Log("FALHA: SAIR não encerrou o jogo");
            Application.Quit(1);
        }

        private IEnumerator Click(Mouse mouse, Button button)
        {
            var rect = (RectTransform)button.transform;
            Vector2 point = rect.TransformPoint(rect.rect.center);

            var pointer = new PointerEventData(EventSystem.current) { position = point };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject == button.gameObject, button.name + " está clicável");

            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return new WaitForSecondsRealtime(0.15f);
        }

        private void Check(bool ok, string what)
        {
            if (!ok) _failures++;
            Log((ok ? "OK    " : "FALHA ") + what);
        }

        private IEnumerator Capture(string name)
        {
            string path = Path.Combine(_folder, name);
            File.Delete(path);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1f);
        }
    }
}
