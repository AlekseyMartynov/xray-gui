using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Project;

static partial class XrayOutbound {
    const string CATEGORY_QUERY_STRING = "Query string param";
    const string CATEGORY_USERINFO_PARAM = "UserInfo param";

    public static JsonObject FromUri(Uri uri) {
        if(!uri.IsAbsoluteUri || uri.Port < 0) {
            throw new UIException("Must be absolute URI with host and port");
        }
        if(uri.AbsolutePath != "/") {
            throw new UIException("URI path must be empty");
        }
        var outbound = uri.Scheme switch {
            "vless" => FromVlessUri(uri),
            "trojan" => FromTrojanUri(uri),
            "ss" => FromShadowsocksUri(uri),
            "https" => FromHttpsUri(uri),
            _ => throw new UIException($"URI scheme '{uri.Scheme}' is not supported"),
        };
        if(AppConfig.Mux > 0) {
            AddMux(outbound);
        }
        return outbound;
    }

    public static SIP003? ExtractSIP003(JsonObject outbound) {
        if(!outbound.TryGetValue(SIP003.KEY, out var value)) {
            return null;
        }

        outbound.Remove(SIP003.KEY);

        if(value is not SIP003 sip003) {
            throw new InvalidOperationException();
        }

        return sip003;
    }

    static void AddMux(JsonObject outbound) {
        var settings = (JsonObject)outbound["settings"];
        if(settings.TryGetValue("flow", out var flow) && FLOW_VISION.Equals(flow)) {
            // https://github.com/XTLS/Xray-core/discussions/5481#discussioncomment-15377500
            return;
        }
        if(!outbound.TryGetValue("streamSettings", out var value)) {
            return;
        }
        var streamSettings = (JsonObject)value;
        if(!streamSettings.TryGetValue("network", out var network)) {
            return;
        }
        if(TYPE_XHTTP.Equals(network)) {
            // Since 25.10.15, default has been changed from 16-32 to 1
            // https://github.com/XTLS/Xray-core/commit/9cc7907
            var xhttpSettings = (JsonObject)streamSettings["xhttpSettings"];
            xhttpSettings["extra"] = new JsonObject {
                ["xmux"] = new JsonObject {
                    ["maxConcurrency"] = AppConfig.Mux,
                }
            };
        } else {
            var protocol = (string)outbound["protocol"];
            if(protocol == "vless") {
                // "Outbound Multiplex is available for VLESS and VMess"
                // "Other outbound protocols use ordinary connections"
                // https://github.com/XTLS/Xray-core/pull/7364
                // https://github.com/XTLS/Xray-core/blob/v26.12.22/infra/conf/xray.go#L369
                // https://xtls.github.io/en/config/outbounds/vless.html#multiplex
                settings["multiplex"] = new JsonObject {
                    ["maxInnerConns"] = AppConfig.Mux,
                };
            } else {
                // TODO
                // https://github.com/AlekseyMartynov/xray-gui/pull/11#issuecomment-8128787058
            }
        }
    }

    [DoesNotReturn]
    static void ThrowParamException(string category, string name, string problem) {
        throw new UIException($"{category} '{name}' {problem}");
    }

    static void ThrowParamNotSupported(string category, string name, string? value) {
        ThrowParamException(category, name, $"with the value '{value}' is not supported");
    }

    static void ValidateParam(string category, string name, string value, params ReadOnlySpan<string> allowedValues) {
        if(allowedValues.Length == 1) {
            if(value != allowedValues[0]) {
                ThrowParamException(category, name, FormatMustBeSetToMessage(allowedValues[0]));
            }
        } else {
            if(!allowedValues.Contains(value)) {
                ThrowParamException(category, name, FormatMustBeOneOfMessage(allowedValues));
            }
        }
    }

    static string FormatMustBeSetToMessage(string value) {
        if(value.Length < 1) {
            return "must be blank";
        }
        return $"must be set to '{value}'";
    }

    static string FormatMustBeOneOfMessage(ReadOnlySpan<string> values) {
        var builder = new StringBuilder();
        foreach(var value in values) {
            if(builder.Length > 0) {
                builder.Append(", ");
            }
            if(value == "") {
                builder.Append("<blank>");
            } else {
                builder.Append('\'').Append(value).Append('\'');
            }
        }
        builder.Insert(0, "must be one of: ");
        return builder.ToString();
    }

    static void ValidateParamNotBlank(string category, string name, [NotNull] string? value) {
        if(String.IsNullOrWhiteSpace(value)) {
            ThrowParamException(category, name, "must not be blank");
        }
    }
}
