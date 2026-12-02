using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace AIControlCenter {
    [DataContract]
    internal sealed class VisualTheme {
        internal static readonly string[] Keys={"Background","Panel","Input","Text","Muted","Accent","Selection","Meter","Button","Border","Hover","Disabled"};
        [DataMember(IsRequired=true)] public int Version=1;
        [DataMember(IsRequired=true)] public string Name,Art,Mode="Fill",Position="Center";
        [DataMember(IsRequired=true)] public Dictionary<string,string> Colors=new Dictionary<string,string>();
        [DataMember(IsRequired=true)] public int Opacity=35;
        internal string Id;
        internal byte[] Header,Wallpaper;
        public override string ToString(){return Name;}
        internal VisualTheme Copy(){var copy=(VisualTheme)MemberwiseClone();copy.Colors=new Dictionary<string,string>(Colors);return copy;}
        internal Color ColorOf(string key){return ColorTranslator.FromHtml(Colors[key]);}
        internal static VisualTheme Built(string id,string art,string values,int level){
            var t=new VisualTheme{Id=id,Name=id,Art=art,Opacity=level};var v=values.Split(' ');
            for(int i=0;i<Keys.Length;i++)t.Colors[Keys[i]]="#"+v[i];return t;
        }
        internal static readonly VisualTheme[] Builtins={
            Built("Arcane Workshop","Lantern","15111F 241C30 100D18 EDE5F4 B6A8C8 D9A441 A76BEE 42D9E8 392B46 624A35 51415E A89AAE",35),
            Built("Orbital Command","Orbital","0C1726 14273B 091321 E3F5FF AFC7D9 6EE6F3 519AFA 46DAEC 203C55 3F627C 315673 92A8B9",58),
            Built("Cozy Cottage","Cottage","302A22 40382D 28251E FFF3DB D6C8B2 EAC28B A8C79A C3D99B 51493A 85745A 675B46 C0B39D",62),
            Built("Midnight","None","151618 222326 101113 F2F2F2 BDBEC2 C4CDD8 A3B4CA C2CED8 323438 505258 45484E ABAEB5",35),
            Built("Daylight","None","F1F4F7 FFFFFF F7F9FC 182331 465668 215C91 396B9A 166B76 E5EDF5 98A8B7 D1E1F0 506174",35)
        };
        internal static readonly string[] Modes={"Fit","Fill","Center"},Positions={"Center","Top","Bottom","Left","Right"};
        internal void Validate(){
            if(Version!=1 || String.IsNullOrWhiteSpace(Name) || Name.Length>60 || Name.Any(Char.IsControl) ||
                !new[]{"Lantern","Orbital","Cottage","None"}.Contains(Art) || !Modes.Contains(Mode) || !Positions.Contains(Position) ||
                Opacity<0 || Opacity>100 || Colors==null || Colors.Count!=Keys.Length ||
                Keys.Any(k=>!Colors.ContainsKey(k)||Colors[k]==null||!Regex.IsMatch(Colors[k],@"\A#[0-9A-Fa-f]{6}\z")))
                throw new InvalidDataException("Invalid or unsupported theme configuration.");
        }
        internal static double Luminance(Color c){
            Func<byte,double> channel=v=>v<=10?v/3294.6:Math.Pow((v/255.0+.055)/1.055,2.4);
            return .2126*channel(c.R)+.7152*channel(c.G)+.0722*channel(c.B);
        }
        internal static double Contrast(Color a,Color b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
        internal string ContrastWarning(){
            foreach(string fg in new[]{"Text","Muted"})foreach(string bg in new[]{"Panel","Background","Button","Input"})
                if(Contrast(ColorOf(fg),ColorOf(bg))<4.5)return fg+" on "+bg+" has low contrast.";
            return "";
        }
    }

    internal static class ThemeFiles {
        const int ImageLimit=6*1024*1024,PackageLimit=14*1024*1024;
        static DataContractJsonSerializer Serializer(){return new DataContractJsonSerializer(typeof(VisualTheme),new DataContractJsonSerializerSettings{UseSimpleDictionaryFormat=true,MaxItemsInObjectGraph=128});}
        static byte[] ReadBounded(Stream input,int limit){
            using(var bytes=new MemoryStream()){var buf=new byte[16384];int n;while((n=input.Read(buf,0,buf.Length))>0){
                if(bytes.Length+n>limit)throw new InvalidDataException("Theme asset exceeds its size limit.");bytes.Write(buf,0,n);
            }return bytes.ToArray();}
        }
        static int BE(byte[] b,int i){return (b[i]<<24)|(b[i+1]<<16)|(b[i+2]<<8)|b[i+3];}
        static void Dimensions(int w,int h){
            if(w<=0||h<=0||w>8192||h>8192||(long)w*h>12000000)throw new InvalidDataException("Artwork exceeds the 12 megapixel limit.");
        }
        static void InspectImage(byte[] b){
            if(b.Length>=33 && b.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) && BE(b,8)==13 && BE(b,12)==0x49484452){
                Dimensions(BE(b,16),BE(b,20));
                for(int i=8;i<=b.Length-12;){int n=BE(b,i);if(n<0||n>b.Length-i-12)throw new InvalidDataException("Invalid PNG chunk.");
                    int type=BE(b,i+4);if(type==0x69434350||type==0x7A545874||type==0x69545874||type==0x6163544C)throw new InvalidDataException("Use a static PNG without compressed metadata.");
                    i+=12+n;if(type==0x49454E44 && i==b.Length)return;
                }
            }else if(b.Length>4 && b[0]==255 && b[1]==216){
                int i=2;while(i+4<b.Length && b[i]==255){while(i<b.Length && b[i]==255)i++;if(i+2>=b.Length)break;
                    int marker=b[i++],n=b[i]*256+b[i+1];if(n<2||n>b.Length-i)break;
                    if((marker==192||marker==193||marker==194)&&n>=8){Dimensions(b[i+5]*256+b[i+6],b[i+3]*256+b[i+4]);return;}i+=n;
                }
            }
            throw new InvalidDataException("Choose a valid PNG or JPEG.");
        }
        internal static byte[] ImportImage(string path){using(var s=File.OpenRead(path))return Normalize(ReadBounded(s,ImageLimit));}
        internal static byte[] Normalize(byte[] bytes){
            InspectImage(bytes);
            using(var s=new MemoryStream(bytes))using(var image=Image.FromStream(s,false,true)){
                Dimensions(image.Width,image.Height);double scale=Math.Min(1,1920.0/Math.Max(image.Width,image.Height));
                using(var bitmap=new Bitmap(Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale))))
                using(var g=Graphics.FromImage(bitmap))using(var result=new MemoryStream()){
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(image,0,0,bitmap.Width,bitmap.Height);
                    bitmap.Save(result,ImageFormat.Png);if(result.Length>ImageLimit)throw new InvalidDataException("Optimized artwork exceeds 6 MiB.");return result.ToArray();
                }
            }
        }
        internal static VisualTheme Read(string path,bool metadataOnly=false){
            using(var file=File.OpenRead(path)){
                if(file.Length>PackageLimit)throw new InvalidDataException("Theme package exceeds 14 MiB.");
                // Bound the directory before ZipArchive allocates entries for untrusted input.
                if(file.Length<22)throw new InvalidDataException("Incomplete theme archive.");
                file.Position=file.Length-22;
                using(var directory=new BinaryReader(file,System.Text.Encoding.UTF8,true)){
                    if(directory.ReadUInt32()!=0x06054b50 || directory.ReadUInt32()!=0)throw new InvalidDataException("Unsupported ZIP directory.");
                    int entries=directory.ReadUInt16();
                    if(entries<1 || entries>3 || directory.ReadUInt16()!=entries)throw new InvalidDataException("Invalid theme entry count.");
                    long size=directory.ReadUInt32(),offset=directory.ReadUInt32();
                    if(size>8192 || offset+size!=file.Length-22 || directory.ReadUInt16()!=0)throw new InvalidDataException("Invalid theme directory.");
                }
                file.Position=0;
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                    var names=new HashSet<string>(StringComparer.Ordinal);VisualTheme theme=null;byte[] header=null,background=null;
                    if(zip.Entries.Count>3)throw new InvalidDataException("Too many theme entries.");
                    foreach(var entry in zip.Entries){
                        string n=entry.FullName;int limit=n=="theme.json"?16384:ImageLimit;
                        if(!names.Add(n)||!(n=="theme.json"||n=="header.png"||n=="background.png")||entry.Length>limit)throw new InvalidDataException("Unexpected theme entry.");
                        if(metadataOnly && n!="theme.json")continue;using(var input=entry.Open()){byte[] bytes=ReadBounded(input,limit);
                            if(bytes.LongLength!=entry.Length)throw new InvalidDataException("Incomplete theme entry.");
                            if(n=="theme.json"){using(var s=new MemoryStream(bytes))theme=(VisualTheme)Serializer().ReadObject(s);}
                            else if(n=="header.png")header=Normalize(bytes);else background=Normalize(bytes);
                        }
                    }
                    if(theme==null)throw new InvalidDataException("Missing theme.json.");theme.Validate();theme.Header=header;theme.Wallpaper=background;return theme;
                }
            }
        }
        internal static void Write(string path,VisualTheme theme){
            theme.Validate();string tmp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    using(var zip=new ZipArchive(f,ZipArchiveMode.Create,true)){
                        using(var s=zip.CreateEntry("theme.json").Open())Serializer().WriteObject(s,theme);
                        WriteImage(zip,"header.png",theme.Header);WriteImage(zip,"background.png",theme.Wallpaper);
                    }f.Flush(true);
                }
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        static void WriteImage(ZipArchive zip,string name,byte[] data){if(data!=null)using(var s=zip.CreateEntry(name,CompressionLevel.NoCompression).Open())s.Write(data,0,data.Length);}
    }
}
