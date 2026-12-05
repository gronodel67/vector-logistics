using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private async void ShowArticleImage(RectTransform panel, ContentBlock block)
        {
            var card = ui.Card(panel);
            var obj = new GameObject("Article image", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement), typeof(ArticleImageLifetime));
            obj.transform.SetParent(card, false);
            var image = obj.GetComponent<RawImage>();
            var layout = obj.GetComponent<LayoutElement>();
            image.raycastTarget = false;
            obj.SetActive(false);
            PlainLabel(card, block.Alt, 14, UiTheme.Muted);
            var asset = Resources.Load<Texture2D>("OnlineHelp/" + block.MediaId);
            if (asset != null)
            {
                Show(asset);
                return;
            }
            var token = contentOperation?.Token ?? new System.Threading.CancellationToken(true);
            try
            {
                byte[] bytes = await Task.Run(() => PublicContent.ImageBytes(block.MediaId, token), token);
                if (token.IsCancellationRequested || obj == null) return;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes, true))
                {
                    UnityEngine.Object.Destroy(texture);
                    return;
                }
                obj.GetComponent<ArticleImageLifetime>().Owned = texture;
                Show(texture);
            }
            catch (Exception) { }

            void Show(Texture2D texture)
            {
                image.texture = texture;
                obj.SetActive(true);
                layout.preferredHeight = Mathf.Clamp(drawer.rect.width * texture.height / texture.width - 22, 104, 440);
            }
        }
    }

    internal sealed class ArticleImageLifetime : MonoBehaviour
    {
        internal Texture2D Owned;
        private void OnDestroy() { if (Owned != null) Destroy(Owned); }
    }
}
