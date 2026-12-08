using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class LocalEndpoint
{
    internal const int Port = 8080;
    internal const string HomeUrl = "http://127.0.0.1:8080/";
    private readonly CookieContainer cookies = new CookieContainer();

    internal bool IsReady()
    {
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(HomeUrl + "api/status");
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            request.Timeout = 2000;
            request.ReadWriteTimeout = 2000;
            request.CookieContainer = cookies;
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                var status = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                object verified;
                object version;
                return status != null && status.TryGetValue("verified", out verified) && true.Equals(verified)
                    && status.TryGetValue("version", out version) && version is string && status.ContainsKey("defaultSources");
            }
        }
        catch (WebException error)
        {
            if (error.Response != null) error.Response.Dispose();
            return false;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (IOException) { return false; }
    }
}
