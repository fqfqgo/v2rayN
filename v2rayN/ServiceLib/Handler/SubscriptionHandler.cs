using System.Net.Http.Headers;

namespace ServiceLib.Handler;

public class SubscriptionHandler(
    Config config,
    bool blProxy,
    Func<bool, string, Task> updateFunc,
    Func<SubItem, Task>? decryptFailedFunc = null)
{
    private readonly Config _config = config;
    private readonly bool _blProxy = blProxy;

    public async Task UpdateProcess(string subId)
    {
        await updateFunc?.Invoke(false, ResUI.MsgUpdateSubscriptionStart);
        var subItem = await ConfigDbQuery.SubItems();

        if (subItem is not { Count: > 0 })
        {
            await updateFunc?.Invoke(false, ResUI.MsgNoValidSubscription);
            return;
        }

        await ConfigTextHandler.ResetDefaultServer();
        var successCount = 0;
        foreach (var item in subItem)
        {
            try
            {
                if (!IsValidSubscription(item, subId))
                {
                    continue;
                }

                var hashCode = $"{item.Remarks}->";
                if (!item.Enabled)
                {
                    await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgSkipSubscriptionUpdate}");
                    continue;
                }

                using var processor = new SubscriptionHandlerProcessor(this, item);
                await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgStartGettingSubscriptions}");

                // Get all subscription content (main subscription + additional subscriptions)
                var (result, decryptFailed) = await processor.DownloadAllSubscriptions();
                if (decryptFailed)
                {
                    await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgSubscriptionDecryptFailed}");
                    if (decryptFailedFunc != null)
                    {
                        await decryptFailedFunc(item);
                    }
                    continue;
                }

                // Process download result
                if (await ProcessDownloadResult(item.Id, result, hashCode))
                {
                    successCount++;
                }

                await updateFunc?.Invoke(false, "-------------------------------------------------------");
            }
            catch (Exception ex)
            {
                var hashCode = $"{item.Remarks}->";
                Logging.SaveLog("UpdateSubscription", ex);
                await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgFailedImportSubscription}: {ex.Message}");
                await updateFunc?.Invoke(false, "-------------------------------------------------------");
            }
        }

        await updateFunc?.Invoke(successCount > 0, $"{ResUI.MsgUpdateSubscriptionEnd}");
    }

    public static async Task<bool> IsUrlDownloadableAsync(string url, string? userAgent)
    {
        url = Utils.GetPunycode(url.TrimEx());
        if (url.IsNullOrEmpty())
        {
            return false;
        }

        var ua = userAgent.IsNullOrEmpty() ? Utils.GetVersion(false) : userAgent;
        var handler = HttpClientHelper.Instance.CreateFallbackHandler(true, new());
        var headersHandler = HttpRequestHeadersHelper.CreateHandler(handler, ua, "*/*", null);
        using var downloadService = new DownloadService
        {
            Handler = headersHandler,
            DisposeHandler = true,
        };
        var (result, _) = await downloadService.TryDownloadStringWithHeaders(url);
        return result.IsNotEmpty();
    }

    private bool IsValidSubscription(SubItem item, string subId)
    {
        var id = item.Id.TrimEx();
        var url = item.Url.TrimEx();

        if (id.IsNullOrEmpty() || url.IsNullOrEmpty())
        {
            return false;
        }

        if (subId.IsNotEmpty() && item.Id != subId)
        {
            return false;
        }

        if (!url.StartsWith(Global.HttpsProtocol) && !url.StartsWith(Global.HttpProtocol))
        {
            return false;
        }

        return true;
    }

    private async Task<bool> ProcessDownloadResult(string id, string result, string hashCode)
    {
        if (result.IsNullOrEmpty())
        {
            await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgSubscriptionDecodingFailed}");
            return false;
        }

        await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgGetSubscriptionSuccessfully}");

        // If result is too short, display content directly
        if (result.Length < 99)
        {
            await updateFunc?.Invoke(false, $"{hashCode}{result}");
        }

        await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgStartParsingSubscription}");

        // Add servers to configuration
        var ret = await ConfigDbHandler.AddBatchServers(result, id, true);
        if (ret <= 0)
        {
            Logging.SaveLog("FailedImportSubscription");
            Logging.SaveLog(result);
        }

        // Update completion message
        await updateFunc?.Invoke(false, ret > 0
            ? $"{hashCode}{ResUI.MsgUpdateSubscriptionEnd}"
            : $"{hashCode}{ResUI.MsgFailedImportSubscription}");

        return ret > 0;
    }

    private static bool IsEncrypted(HttpHeaders? headers)
    {
        return headers?.TryGetValues("Subscription-Encryption", out var values) == true
               && values.Any(value => value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryDecryptSubscription(string? loginPassword, string base64Data, out string decrypted)
    {
        decrypted = string.Empty;
        var password = loginPassword?.Trim();
        if (password.IsNullOrEmpty() || base64Data.IsNullOrEmpty())
        {
            return false;
        }

        try
        {
            var encoded = base64Data.Trim()
                .Replace("\r", "")
                .Replace("\n", "")
                .Replace(" ", "")
                .Replace('_', '/')
                .Replace('-', '+');
            var raw = Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '='));
            if (raw.Length <= 16)
            {
                return false;
            }

            using var aes = Aes.Create();
            aes.Key = Convert.FromHexString(Utils.GetMd5(password));
            aes.IV = raw[..16];
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            decrypted = Encoding.UTF8.GetString(aes.CreateDecryptor().TransformFinalBlock(raw, 16, raw.Length - 16));
            return decrypted.IsNotEmpty();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SubscriptionDecryptFailed", ex);
            return false;
        }
    }

    private class SubscriptionHandlerProcessor : IDisposable
    {
        private readonly DownloadService[] _downloadServices;
        private readonly SubscriptionHandler _handler;
        private readonly SubItem _item;

        public SubscriptionHandlerProcessor(SubscriptionHandler handler, SubItem item)
        {
            _handler = handler;
            _item = item;
            _downloadServices = CreateDownloadHandler();
        }

        private DownloadService[] CreateDownloadHandler()
        {
            if (!HttpRequestHeadersHelper.TryParse(_item.RequestHeaders, out var requestHeaders))
            {
                throw new FormatException(ResUI.SubRequestHeadersInvalid);
            }

            var userAgent = _item.UserAgent.IsNullOrEmpty() ? Utils.GetVersion(false) : _item.UserAgent;
            var handler = HttpClientHelper.Instance.CreateFallbackHandler(_handler._blProxy, new());
            var headersHandler = HttpRequestHeadersHelper.CreateHandler(handler, userAgent, "*/*", requestHeaders);
            return
            [
                new DownloadService
                {
                    Handler = headersHandler,
                    DisposeHandler = true,
                },
            ];
        }

        private async Task<(string Content, HttpHeaders? Headers)> DownloadSubscriptionContent(string url)
        {
            foreach (var downloadService in _downloadServices)
            {
                var (result, headers) = await downloadService.TryDownloadStringWithHeaders(url);
                if (!result.IsNullOrEmpty())
                {
                    return (result!, headers);
                }
            }

            return (string.Empty, null);
        }

        public async Task<(string Result, bool DecryptFailed)> DownloadAllSubscriptions()
        {
            var (result, headers) = await DownloadMainSubscription();
            if (IsEncrypted(headers))
            {
                if (!TryDecryptSubscription(_item.LoginPassword, result, out result))
                {
                    return (string.Empty, true);
                }
            }

            if (_item.ConvertTarget.IsNullOrEmpty() && _item.MoreUrl.TrimEx().IsNotEmpty())
            {
                var additional = await DownloadAdditionalSubscriptions(result);
                if (additional.DecryptFailed)
                {
                    return (string.Empty, true);
                }
                result = additional.Result;
            }

            return (result, false);
        }

        private async Task<(string Content, HttpHeaders? Headers)> DownloadMainSubscription()
        {
            var url = Utils.GetPunycode(_item.Url.TrimEx());

            if (_item.ConvertTarget.IsNotEmpty())
            {
                var subConvertUrl = _handler._config.GuiItem.SubConvertUrl.IsNullOrEmpty()
                    ? Global.SubConvertUrls.FirstOrDefault()
                    : _handler._config.GuiItem.SubConvertUrl;

                url = string.Format(subConvertUrl!, Utils.UrlEncode(url));

                if (!url.Contains("target="))
                {
                    url += $"&target={_item.ConvertTarget}";
                }

                if (!url.Contains("config="))
                {
                    url += $"&config={Global.SubConvertConfig.FirstOrDefault()}";
                }
            }

            return await DownloadSubscriptionContent(url);
        }

        private async Task<(string Result, bool DecryptFailed)> DownloadAdditionalSubscriptions(string mainResult)
        {
            var result = mainResult;

            if (result.IsNotEmpty() && Utils.IsBase64String(result))
            {
                result = Utils.Base64Decode(result);
            }

            var lstUrl = _item.MoreUrl.TrimEx().Split(",") ?? [];
            foreach (var it in lstUrl)
            {
                var url2 = Utils.GetPunycode(it);
                if (url2.IsNullOrEmpty())
                {
                    continue;
                }

                var (additionalResult, headers) = await DownloadSubscriptionContent(url2);

                if (additionalResult.IsNotEmpty())
                {
                    if (IsEncrypted(headers))
                    {
                        if (!TryDecryptSubscription(_item.LoginPassword, additionalResult, out additionalResult))
                        {
                            return (string.Empty, true);
                        }
                        result += Environment.NewLine + additionalResult;
                    }
                    else if (Utils.IsBase64String(additionalResult))
                    {
                        result += Environment.NewLine + Utils.Base64Decode(additionalResult);
                    }
                    else
                    {
                        result += Environment.NewLine + additionalResult;
                    }
                }
            }

            return (result, false);
        }

        public void Dispose()
        {
            foreach (var downloadService in _downloadServices)
            {
                downloadService.Dispose();
            }
        }
    }
}
