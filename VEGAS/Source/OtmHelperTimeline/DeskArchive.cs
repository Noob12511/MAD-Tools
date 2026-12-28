using System;
using System.IO;
using System.Security.Cryptography;

namespace OtmTimeline {
 internal static class DeskArchive {
    internal const string Url="https://github.com/Shikieiki78/Eiki-YTPMV-Maker/releases/download/v1.0.0/Eiki-YTPMV-Maker-v1.0.0.zip";
    internal const string Name="Eiki-YTPMV-Maker-v1.0.0.zip";
    internal const string Digest="9a6558ee99db5a1854e2b2409f13e5c993c03adca7c318cab3a4c611723d113f";
    internal static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools","Desk");
    internal static readonly string Archive=Path.Combine(Home,Name);
    internal static byte[] Read(string path){
        if(!File.Exists(path)||new FileInfo(path).Length!=696646)return null;
        var bytes=File.ReadAllBytes(path);
        using(var sha=SHA256.Create())
            return String.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""),Digest,StringComparison.OrdinalIgnoreCase)?bytes:null;
    }
    internal static bool Available {
        get {try{return Read(Archive)!=null;}catch{return false;}}
    }
 }
}
