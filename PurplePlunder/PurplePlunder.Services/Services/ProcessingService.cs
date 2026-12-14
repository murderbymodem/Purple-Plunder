using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using PurplePlunder.Core.Models;
using PurplePlunder.Services.Interfaces;
using PurplePlunder.Shared.Helpers;
using PurplePlunder.Shared.IO;

namespace PurplePlunder.Services.Services
{
    internal class ProcessingService : IProcessingService
    {
        #region Constants

        /// <summary>
        /// Windows and the Linux AppImage ship ffmpeg next to the application.
        /// Other Linux builds fall back to the ffmpeg on the PATH.
        /// </summary>
        public string FFMPEGExe
        {
            get
            {
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    return Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
                }

                string bundled = Path.Combine(AppContext.BaseDirectory, "ffmpeg");

                return File.Exists(bundled) ? bundled : "ffmpeg";
            }
        }

        #endregion Constants

        #region Properties

        #endregion Properties

        #region Methods

        public IEnumerable<string> ConcatParts(Action<string> log, Action<string> setStatus, Action<double> setProgress,
            VodPlaylist vodPlaylist, string concatFile)
        {
            var warnings = new List<string>();
            
            setStatus("Merging files");
            setProgress(0);

            log(Environment.NewLine + Environment.NewLine + "Merging all VOD parts into '" + concatFile + "'...");

            using (FileStream outputStream = new FileStream(concatFile, FileMode.OpenOrCreate, FileAccess.Write))
            {
                VodPlaylistPart initSegment = vodPlaylist.InitSegment;

                if (initSegment != null)
                {
                    if (File.Exists(initSegment.LocalFile))
                    {
                        using (FileStream initStream = new FileStream(initSegment.LocalFile, FileMode.Open, FileAccess.Read))
                        {
                            int maxBytes;
                            byte[] buffer = new byte[4096];

                            while ((maxBytes = initStream.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                outputStream.Write(buffer, 0, maxBytes);
                            }
                        }

                        FileSystem.DeleteFile(initSegment.LocalFile);
                    }
                    else
                    {
                        warnings.Add($"Warning: missing VOD init segment: {initSegment.LocalFile}");
                    }
                }

                int partsCount = vodPlaylist.Count;

                for (int i = 0; i < partsCount; i++)
                {
                    VodPlaylistPart part = vodPlaylist[i];

                    if (!File.Exists(part.LocalFile)) {
                        warnings.Add($"Warning: missing VOD segment: {part.LocalFile}");
                        continue;
                    }

                    using (FileStream partStream = new FileStream(part.LocalFile, FileMode.Open, FileAccess.Read))
                    {
                        int maxBytes;
                        byte[] buffer = new byte[4096];

                        while ((maxBytes = partStream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            outputStream.Write(buffer, 0, maxBytes);
                        }
                    }

                    FileSystem.DeleteFile(part.LocalFile);

                    setProgress(i * 100 / partsCount);
                }
            }

            setProgress(100);
            return warnings;
        }


        public void ConvertVideo(Action<string> log, Action<string> setStatus, Action<double> setProgress,
            Action<bool> setIsIndeterminate, string sourceFile, string outputFile, CropInfo cropInfo,
            string metadataFile = null, string coverFile = null)
        {
            setStatus("Converting Video");
            setIsIndeterminate(true);

            log(Environment.NewLine + Environment.NewLine + "Executing '" + FFMPEGExe + "' on '" + sourceFile + "'...");

            ProcessStartInfo psi = new ProcessStartInfo(FFMPEGExe)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardErrorEncoding = Encoding.UTF8,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            psi.ArgumentList.Add("-y");

            if (cropInfo.CropStart)
            {
                psi.ArgumentList.Add("-ss");
                psi.ArgumentList.Add(cropInfo.Start.ToString(CultureInfo.InvariantCulture));
            }

            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(sourceFile);

            if (metadataFile != null)
            {
                // Video info and chapters (second input, has no streams)
                psi.ArgumentList.Add("-i");
                psi.ArgumentList.Add(metadataFile);
            }

            if (coverFile != null)
            {
                // Thumbnail as cover art (MP4 only, Matroska would turn it into a second video track)
                psi.ArgumentList.Add("-i");
                psi.ArgumentList.Add(coverFile);
            }

            psi.ArgumentList.Add("-analyzeduration");
            psi.ArgumentList.Add(int.MaxValue.ToString(CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("-probesize");
            psi.ArgumentList.Add(int.MaxValue.ToString(CultureInfo.InvariantCulture));
            if (coverFile != null)
            {
                psi.ArgumentList.Add("-map");
                psi.ArgumentList.Add("0:v:0");
                psi.ArgumentList.Add("-map");
                psi.ArgumentList.Add("0:a:0?");
                psi.ArgumentList.Add("-map");
                psi.ArgumentList.Add((metadataFile != null ? "2" : "1") + ":0");
                psi.ArgumentList.Add("-disposition:v:1");
                psi.ArgumentList.Add("attached_pic");
            }

            psi.ArgumentList.Add("-c:v");
            psi.ArgumentList.Add("copy");
            psi.ArgumentList.Add("-c:a");
            psi.ArgumentList.Add("copy");

            if (metadataFile != null)
            {
                psi.ArgumentList.Add("-map_metadata");
                psi.ArgumentList.Add("1");
                psi.ArgumentList.Add("-map_chapters");
                psi.ArgumentList.Add("1");

                if (outputFile.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                {
                    // MP4 stores the length of each chapter as a 32-bit number of ticks of the movie timescale.
                    // FFmpeg 9.0 and newer derive that timescale from the streams: 1/90000 s for MPEG-TS downloads
                    // (overflows after ~13 hours) and 1/720000 s for the fMP4 1440p source and live recordings
                    // (90 kHz video + 48 kHz audio, overflows after ~1.6 hours), which corrupts longer chapters.
                    // Milliseconds (FFmpeg's former default) last for 49 days.
                    psi.ArgumentList.Add("-movie_timescale");
                    psi.ArgumentList.Add("1000");
                }
            }

            if (cropInfo.CropEnd)
            {
                psi.ArgumentList.Add("-t");
                psi.ArgumentList.Add(cropInfo.Length.ToString(CultureInfo.InvariantCulture));
            }

            psi.ArgumentList.Add(outputFile);

            log(Environment.NewLine + "Command line arguments: " + string.Join(" ", psi.ArgumentList) + Environment.NewLine);

            using (Process p = new Process())
            {
                FixedSizeQueue<string> logQueue = new FixedSizeQueue<string>(200);

                TimeSpan duration = TimeSpan.FromSeconds(cropInfo.Length);

                DataReceivedEventHandler outputDataReceived = new DataReceivedEventHandler((s, e) =>
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data))
                        {
                            string dataTrimmed = e.Data.Trim();

                            logQueue.Enqueue(dataTrimmed);

                            if (dataTrimmed.StartsWith("frame", StringComparison.OrdinalIgnoreCase) &&
                                duration != TimeSpan.Zero)
                            {
                                string timeStr = dataTrimmed.Substring(dataTrimmed.IndexOf("time") + 4).Trim();
                                timeStr = timeStr.Substring(timeStr.IndexOf("=") + 1).Trim();
                                timeStr = timeStr.Substring(0, timeStr.IndexOf(" ")).Trim();

                                if (TimeSpan.TryParse(timeStr, out TimeSpan current))
                                {
                                    setIsIndeterminate(false);
                                    setProgress(current.TotalMilliseconds / duration.TotalMilliseconds * 100);
                                }
                                else
                                {
                                    setIsIndeterminate(true);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        log(Environment.NewLine + "An error occured while reading '" + FFMPEGExe + "' output stream!" +
                            Environment.NewLine + Environment.NewLine + ex.ToString());
                    }
                });

                p.OutputDataReceived += outputDataReceived;
                p.ErrorDataReceived += outputDataReceived;
                p.StartInfo = psi;
                p.Start();
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();
                p.WaitForExit();

                if (p.ExitCode == 0)
                {
                    log(Environment.NewLine + "Video conversion complete!");
                }
                else
                {
                    if (!logQueue.IsEmpty)
                    {
                        foreach (string line in logQueue)
                        {
                            log(Environment.NewLine + line);
                        }
                    }

                    throw new ApplicationException("An error occured while converting the video!");
                }
            }
        }

        public bool ExtractFrame(string videoFile, string imageFile, double positionSeconds)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(FFMPEGExe)
                {
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                foreach (string arg in new[]
                         {
                             "-y", "-v", "error", "-ss", positionSeconds.ToString("0.###", CultureInfo.InvariantCulture),
                             "-i", videoFile, "-frames:v", "1", "-q:v", "2", imageFile
                         })
                {
                    psi.ArgumentList.Add(arg);
                }

                using (Process p = Process.Start(psi))
                {
                    // Read both streams so FFmpeg cannot block on a full pipe
                    System.Threading.Tasks.Task<string> stdout = p.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> stderr = p.StandardError.ReadToEndAsync();

                    if (!p.WaitForExit(120000))
                    {
                        p.Kill(true);
                        return false;
                    }

                    System.Threading.Tasks.Task.WaitAll(stdout, stderr);

                    return p.ExitCode == 0 && File.Exists(imageFile) && new FileInfo(imageFile).Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public (double Brightness, double Contrast)? GetFrameStats(string file, double positionSeconds)
        {
            const int width = 64;
            const int height = 36;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(FFMPEGExe)
                {
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                List<string> args = new List<string> { "-v", "error" };

                if (positionSeconds > 0)
                {
                    args.Add("-ss");
                    args.Add(positionSeconds.ToString("0.###", CultureInfo.InvariantCulture));
                }

                // A tiny grayscale copy of the frame is enough to tell black, faded or single color screens apart
                args.AddRange(new[]
                {
                    "-i", file, "-frames:v", "1", "-vf", $"scale={width}:{height}:flags=area,format=gray",
                    "-f", "rawvideo", "-"
                });

                foreach (string arg in args)
                {
                    psi.ArgumentList.Add(arg);
                }

                using (Process p = Process.Start(psi))
                using (MemoryStream pixels = new MemoryStream())
                {
                    System.Threading.Tasks.Task<string> stderr = p.StandardError.ReadToEndAsync();
                    System.Threading.Tasks.Task copy = p.StandardOutput.BaseStream.CopyToAsync(pixels);

                    if (!p.WaitForExit(60000))
                    {
                        p.Kill(true);
                        return null;
                    }

                    System.Threading.Tasks.Task.WaitAll(copy, stderr);

                    byte[] data = pixels.ToArray();

                    if (p.ExitCode != 0 || data.Length < width * height)
                    {
                        return null;
                    }

                    double mean = 0;

                    for (int i = 0; i < width * height; i++)
                    {
                        mean += data[i];
                    }

                    mean /= width * height;

                    double variance = 0;

                    for (int i = 0; i < width * height; i++)
                    {
                        variance += (data[i] - mean) * (data[i] - mean);
                    }

                    return (mean, Math.Sqrt(variance / (width * height)));
                }
            }
            catch
            {
                return null;
            }
        }

        #endregion Methods
    }
}