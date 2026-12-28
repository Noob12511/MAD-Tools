using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Collections.Generic;
namespace OtmTimeline {
 internal static class DeskPackage {
    internal static Dictionary<string,byte[]> Load(){
        var bytes=DeskArchive.Read(DeskArchive.Archive);
        if(bytes==null)throw new IOException("请在安装器中选择动效台组件。");
        var result=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        using(var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read,false,Encoding.UTF8)){
            foreach(var file in zip.Entries){
                string path=file.FullName.Substring(file.FullName.IndexOf('/')+1);
                if(path!="index.html"&&path!="LICENSE"&&!path.StartsWith("assets/",StringComparison.Ordinal))continue;
                if(path.EndsWith("/"))continue;
                using(var entry=file.Open())using(var buffer=new MemoryStream()){
                    entry.CopyTo(buffer);result[path]=buffer.ToArray();
                }
            }
        }
        var utf=Encoding.UTF8;
        result["index.html"]=utf.GetBytes(utf.GetString(result["index.html"]).Replace("<div class=\"header-actions\">",Glue.Header).Replace("</head>",Glue.Style+"</head>"));
        result["assets/app.js"]=utf.GetBytes(utf.GetString(result["assets/app.js"]).Replace("$('startup-error').remove();","$('startup-error').remove();\n"+Glue.Link));
        result["assets/transport.js"]=utf.GetBytes(utf.GetString(result["assets/transport.js"]).Replace("return {audioPending:",Glue.Transport+"return {connectVegas,audioPending:"));
        return result;
    }
 }
}

