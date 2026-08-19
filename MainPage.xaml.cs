using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Microsoft.ML.OnnxRuntimeGenAI;

namespace SDKTemplate
{
    public sealed partial class MainPage : Page
    {
        private Model _model;
        private Tokenizer _tokenizer;
        private bool _isModelLoaded = false;

        // FIX 3: HttpClient como campo de instancia para evitar agotamiento de sockets
        private readonly HttpClient _httpClient;

        // Para manejar el teclado virtual de Xbox
        private InputPane _inputPane;

        public MainPage()
        {
            InitializeComponent();

            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Kore/1.0");

            Loaded += MainPage_Loaded;
        }

        // ─────────────────────────────────────────────
        //  CARGA DEL MODELO
        // ─────────────────────────────────────────────
        private void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            BtnEnviar.IsEnabled = false;
            TxtRespuesta.Text = "Cargando modelo, espera...";

            // Configurar el teclado virtual para Xbox
            _inputPane = InputPane.GetForCurrentView();
            _inputPane.Showing += InputPane_Showing;
            _inputPane.Hiding += InputPane_Hiding;

            // Dar foco al TextBox automáticamente con el control de Xbox
            TxtPregunta.Focus(FocusState.Programmatic);

            Task.Run(() =>
            {
                try
                {
                    string modelPath = Path.Combine(
                        Windows.ApplicationModel.Package.Current.InstalledLocation.Path, "Phi3");

                    _model = new Model(modelPath);
                    _tokenizer = new Tokenizer(_model);

                    var _1 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                    {
                        TxtRespuesta.Text = "✅ ¡Hola! Soy Kore, escríbeme algo.";
                        TxtStatus.Text = "En línea";
                        BtnEnviar.IsEnabled = true;
                        _isModelLoaded = true;
                    });
                }
                catch (Exception ex)
                {
                    var _1 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                    {
                        TxtRespuesta.Text = "❌ Error al cargar el modelo:\n" + ex.Message;
                        TxtStatus.Text = "Error";
                    });
                }
            });
        }

        // ─────────────────────────────────────────────
        //  TECLADO VIRTUAL XBOX — sube y baja la UI
        //  FIX 1: InputRow ahora existe en el XAML
        // ─────────────────────────────────────────────
        private void InputPane_Showing(InputPane sender, InputPaneVisibilityEventArgs args)
        {
            double keyboardHeight = args.OccludedRect.Height;
            InputRow.Margin = new Windows.UI.Xaml.Thickness(24, 8, 24, keyboardHeight + 8);
            args.EnsuredFocusedElementInView = true;
        }

        private void InputPane_Hiding(InputPane sender, InputPaneVisibilityEventArgs args)
        {
            InputRow.Margin = new Windows.UI.Xaml.Thickness(24, 8, 24, 24);
        }

        // ─────────────────────────────────────────────
        //  FOCUS DEL TEXTBOX
        // ─────────────────────────────────────────────
        private void TxtPregunta_GotFocus(object sender, RoutedEventArgs e)
        {
            TxtPregunta.BorderBrush = new Windows.UI.Xaml.Media.SolidColorBrush(
                Windows.UI.Color.FromArgb(255, 0, 245, 255)); // cian brillante
        }

        private void TxtPregunta_LostFocus(object sender, RoutedEventArgs e)
        {
            TxtPregunta.BorderBrush = new Windows.UI.Xaml.Media.SolidColorBrush(
                Windows.UI.Color.FromArgb(68, 0, 245, 255)); // cian tenue
        }

        // ─────────────────────────────────────────────
        //  BÚSQUEDA EN DUCKDUCKGO
        //  FIX 3: usa _httpClient en lugar de new HttpClient()
        // ─────────────────────────────────────────────
        private async Task<string> SearchDuckDuckGo(string query)
        {
            try
            {
                string url = "https://api.duckduckgo.com/?q="
                    + Uri.EscapeDataString(query)
                    + "&format=json&no_html=1&skip_disambig=1";

                string json = await _httpClient.GetStringAsync(url);

                string result = ExtractJsonValue(json, "AbstractText");
                if (string.IsNullOrWhiteSpace(result))
                {
                    result = ExtractJsonValue(json, "Answer");
                }

                return result ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        private string ExtractJsonValue(string json, string key)
        {
            string search = "\"" + key + "\":\"";
            int start = json.IndexOf(search);
            if (start == -1)
            {
                return "";
            }

            start += search.Length;
            int end = json.IndexOf("\"", start);
            if (end == -1)
            {
                return "";
            }

            string value = json.Substring(start, end - start);
            value = value.Replace("\\n", " ").Replace("\\\"", "\"").Replace("\\/", "/");
            return value.Trim();
        }

        // ─────────────────────────────────────────────
        //  BOTÓN ENVIAR
        // ─────────────────────────────────────────────
        private void BtnEnviar_Click(object sender, RoutedEventArgs e)
        {
            if (!_isModelLoaded)
            {
                return;
            }

            string prompt = TxtPregunta.Text;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            TxtPregunta.Text = "";
            BtnEnviar.IsEnabled = false;
            TxtRespuesta.Text = "🔍 Buscando en internet...";

            Task.Run(async () =>
            {
                string searchResult = await SearchDuckDuckGo(prompt);
                GenerateResponse(prompt, searchResult);
            });
        }

        // ─────────────────────────────────────────────
        //  GENERACIÓN — API v0.14.x de OnnxRuntimeGenAI
        //  FIX 2: update final de TxtRespuesta después del loop
        //         para evitar race condition con los RunAsync del loop
        // ─────────────────────────────────────────────
        private void GenerateResponse(string prompt, string searchResult)
        {
            try
            {
                var _2 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    TxtRespuesta.Text = "⏳ Generando respuesta...";
                });

                string systemContent;
                if (!string.IsNullOrWhiteSpace(searchResult))
                {
                    systemContent =
                        "Eres Kore, una asistente de IA inteligente y amable. " +
                        "Tienes acceso a esta información actualizada de internet:\n" +
                        searchResult + "\n" +
                        "Usa esa información para responder de forma directa y concisa.";
                }
                else
                {
                    systemContent =
                        "Eres Kore, una asistente de IA inteligente y amable. " +
                        "Responde de forma directa y concisa.";
                }

                string systemPrompt = "<|system|>\n" + systemContent + "<|end|>\n";
                string userTurn = "<|user|>\n" + prompt + "<|end|>\n";
                string assistantTurn = "<|assistant|>\n";
                string fullPrompt = systemPrompt + userTurn + assistantTurn;

                Sequences inputSequences = _tokenizer.Encode(fullPrompt);

                GeneratorParams generatorParams = new GeneratorParams(_model);
                generatorParams.SetSearchOption("max_length", 512);
                generatorParams.SetSearchOption("temperature", 0.7);

                Generator generator = new Generator(_model, generatorParams);
                generator.AppendTokenSequences(inputSequences);

                TokenizerStream tokenizerStream = _tokenizer.CreateStream();
                string fullResponse = "";

                while (!generator.IsDone())
                {
                    generator.GenerateNextToken();
                    int lastTokenId = generator.GetSequence(0)[generator.GetSequence(0).Length - 1];
                    string token = tokenizerStream.Decode(lastTokenId);
                    fullResponse += token;

                    // Actualizar la UI con cada token (streaming visual)
                    string snapshot = fullResponse;
                    var _3 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                    {
                        TxtRespuesta.Text = snapshot;
                    });
                }

                // FIX 2: update final con Normal priority garantiza que el texto
                // completo quede fijado después de que todos los snapshots del loop
                // hayan sido procesados por el dispatcher
                string finalText = fullResponse;
                generator.Dispose();
                tokenizerStream.Dispose();
                generatorParams.Dispose();
                inputSequences.Dispose();

                var _1 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    TxtRespuesta.Text = finalText;
                });
            }
            catch (Exception ex)
            {
                var _1 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    TxtRespuesta.Text = "❌ Error al generar:\n" + ex.Message;
                });
            }
            finally
            {
                var _1 = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    BtnEnviar.IsEnabled = true;
                });
            }
        }
    }
}
