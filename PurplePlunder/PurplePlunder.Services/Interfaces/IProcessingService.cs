using System;
using System.Collections.Generic;
using PurplePlunder.Core.Models;

namespace PurplePlunder.Services.Interfaces
{
    public interface IProcessingService
    {
        string FFMPEGExe { get; }

        IEnumerable<string> ConcatParts(Action<string> log, Action<string> setStatus, Action<double> setProgress, VodPlaylist vodPlaylist, string concatFile);

        void ConvertVideo(Action<string> log, Action<string> setStatus, Action<double> setProgress, Action<bool> setIsIndeterminate, string sourceFile, string outputFile, CropInfo cropInfo, string metadataFile = null, string coverFile = null);

        /// <summary>
        /// Saves one frame of the video as a JPEG image. Returns false if that fails.
        /// </summary>
        bool ExtractFrame(string videoFile, string imageFile, double positionSeconds);
    }
}