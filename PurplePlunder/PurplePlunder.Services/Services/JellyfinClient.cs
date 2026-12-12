using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;

namespace PurplePlunder.Services.Services
{
    /// <summary>
    /// Tells a Jellyfin server to scan for a finished download, so it shows up without real time monitoring
    /// (which picks up and locks the recording while a live capture is still running)
    /// </summary>
    public static class JellyfinClient
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        public static bool IsConfigured(string serverUrl, string apiKey)
        {
            return !string.IsNullOrWhiteSpace(serverUrl) && !string.IsNullOrWhiteSpace(apiKey);
        }

        /// <summary>
        /// Checks the server address and API key, returns the server name
        /// </summary>
        public static string Test(string serverUrl, string apiKey)
        {
            JObject info = JObject.Parse(Send(HttpMethod.Get, serverUrl, apiKey, "System/Info"));
            return (string)info["ServerName"] + " (Jellyfin " + (string)info["Version"] + ")";
        }

        /// <summary>
        /// Scans the library that contains the video, like "Scan Library" in Jellyfin. When no library folder
        /// matches the path (e.g. Jellyfin runs on another machine and sees the share under a different path),
        /// all libraries are scanned. Never throws, a failed refresh must not fail a finished download.
        /// </summary>
        public static void RefreshLibrary(string serverUrl, string apiKey, string videoFile, Action<string> log)
        {
            if (!IsConfigured(serverUrl, apiKey))
            {
                return;
            }

            try
            {
                log(Environment.NewLine + Environment.NewLine + "Asking Jellyfin to scan for the new video...");

                JArray libraries = JArray.Parse(Send(HttpMethod.Get, serverUrl, apiKey, "Library/VirtualFolders"));

                List<JToken> matches = libraries
                    .Where(l => (l["Locations"] as JArray)?.Any(loc => IsInFolder(videoFile, (string)loc)) == true)
                    .ToList();

                if (matches.Count == 0)
                {
                    Send(HttpMethod.Post, serverUrl, apiKey, "Library/Refresh");
                    log(" done! No library folder matches the video path, all libraries are being scanned.");
                    return;
                }

                foreach (JToken library in matches)
                {
                    Send(HttpMethod.Post, serverUrl, apiKey, "Items/" + Uri.EscapeDataString((string)library["ItemId"]) +
                        "/Refresh?Recursive=true&MetadataRefreshMode=Default&ImageRefreshMode=Default" +
                        "&ReplaceAllMetadata=false&ReplaceAllImages=false");
                }

                log(" done! Scanning library '" + string.Join("', '", matches.Select(l => (string)l["Name"])) + "'.");
            }
            catch (Exception ex)
            {
                log(" failed!" + Environment.NewLine + ex.Message);
            }
        }

        private static bool IsInFolder(string file, string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return false;
            }

            try
            {
                string fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) +
                                    Path.DirectorySeparatorChar;
                StringComparison comparison = OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;

                return Path.GetFullPath(file).StartsWith(fullFolder, comparison);
            }
            catch
            {
                // Not a valid local path, e.g. a Linux path reported by a server on another machine
                return false;
            }
        }

        private static string Send(HttpMethod method, string serverUrl, string apiKey, string path)
        {
            Uri uri = new Uri(new Uri(serverUrl.Trim().TrimEnd('/') + "/"), path);

            using (HttpRequestMessage request = new HttpRequestMessage(method, uri))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("MediaBrowser", "Token=\"" + apiKey.Trim() + "\"");

                using (HttpResponseMessage response = _httpClient.Send(request))
                {
                    string body = new StreamReader(response.Content.ReadAsStream()).ReadToEnd();

                    if (!response.IsSuccessStatusCode)
                    {
                        throw new HttpRequestException("Jellyfin answered " + (int)response.StatusCode + " " +
                                                       response.ReasonPhrase +
                                                       ((int)response.StatusCode == 401 ? " (check the API key)" : ""));
                    }

                    return body;
                }
            }
        }
    }
}
