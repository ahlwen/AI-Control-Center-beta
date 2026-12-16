using System;
using System.Globalization;
using System.IO;

namespace AIControlCenter
{
    internal static class ArcaneCyclesScore
    {
        internal static string Location {
            get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AIControlCenter","ArcaneCycles","best.txt");}
        }
        internal static int Read(string path){
            try{
                using(var file=File.OpenRead(path)){
                    if(file.Length>32)return 0;
                    using(var reader=new StreamReader(file)){
                        int best;
                        if(Int32.TryParse(reader.ReadToEnd().Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out best))return best;
                    }
                }
            }catch(Exception){ /* Optional local record. */ }
            return 0;
        }
        internal static void Save(string path,int best){
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try{
                if(best<=Read(path))return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp,best.ToString(CultureInfo.InvariantCulture));
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }catch(Exception){
                try{File.Delete(temp);}catch(Exception){}
            }
        }
    }
}
