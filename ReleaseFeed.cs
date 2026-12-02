using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Authentication;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AIControlCenter
{
    [DataContract] internal sealed class ReleaseAsset
    {
        [DataMember] internal string name, browser_download_url, digest, state;
        [DataMember] internal long size;
    }
    [DataContract] internal sealed class PublicRelease
    {
        [DataMember(IsRequired=true)] internal bool draft, prerelease;
        [DataMember] internal string tag_name, body;
        [DataMember] internal ReleaseAsset[] assets;
        internal Version Version;
        internal ReleaseAsset Package, Checksum;
    }
    internal static class ReleaseFeed
    {
        internal const string Repo="ahlwen/AI-Control-Center-beta";
        const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
        internal const int MaxPackage=32*1024*1024;
        static readonly HttpClient Client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,SslProtocols=SslProtocols.Tls12});
        internal static readonly Version Installed=typeof(ReleaseFeed).Assembly.GetName().Version;
        internal static string Hash(Stream input){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        internal static string FileHash(string path){using(var f=File.OpenRead(path))return Hash(f);}
        internal static PublicRelease Parse(Stream stream,Version installed)
        {
            var release=(PublicRelease)new DataContractJsonSerializer(typeof(PublicRelease)).ReadObject(stream);
            if(release==null || release.draft || release.prerelease)return null;
            var tag=release.tag_name??"";
            Version parsed;
            if(!Regex.IsMatch(tag,@"\Av(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)\z") || !Version.TryParse(tag.Substring(1),out parsed))
                throw new InvalidDataException("Unsupported stable release tag.");
            release.Version=new Version(parsed.Major,parsed.Minor,parsed.Build,0);
            if(release.Version<=installed)return null;
            string name="AI-Control-Center-"+tag+"-Windows-x64.zip";
            release.Package=Asset(release,name,MaxPackage);
            release.Checksum=Asset(release,name+".sha256",512);
            if(!Regex.IsMatch(release.Package.digest??"",@"\Asha256:[0-9a-f]{64}\z"))throw new InvalidDataException("GitHub asset digest missing or invalid.");
            return release;
        }
        static ReleaseAsset Asset(PublicRelease release,string name,long limit){
            var matches=(release.assets??new ReleaseAsset[0]).Where(a=>a!=null && a.name==name).ToArray();
            if(matches.Length!=1 || matches[0].size<=0 || matches[0].size>limit || matches[0].state!="uploaded" ||
                matches[0].browser_download_url!="https://github.com/"+Repo+"/releases/download/"+release.tag_name+"/"+name)
                throw new InvalidDataException("Required release asset is missing or invalid: "+name);
            return matches[0];
        }
        internal static bool Delivery(Uri u){
            return u!=null && u.IsAbsoluteUri && u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" && u.Fragment=="" &&
                (u.Host=="release-assets.githubusercontent.com" || u.Host=="objects.githubusercontent.com");
        }
        static async Task<bool> Transfer(HttpClient client,string url,Stream output,long limit,long expected,Action<int> progress,bool metadata,CancellationToken token)
        {
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)){
                deadline.CancelAfter(TimeSpan.FromSeconds(metadata?20:120));
                var uri=new Uri(url);
                for(int redirects=0;redirects<4;redirects++){
                    using(var request=new HttpRequestMessage(HttpMethod.Get,uri)){
                        request.Headers.UserAgent.ParseAdd("AI-Control-Center/"+Installed.ToString(3));
                        using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false)){
                            int status=(int)response.StatusCode;
                            if(status>=300 && status<400){
                                if(metadata || !Delivery(response.Headers.Location))throw new IOException("Unexpected download redirect.");
                                uri=response.Headers.Location;continue;
                            }
                            if(metadata && status==404)return false;
                            if(status==403 || status==429)throw new IOException("GitHub limited or denied this check. Try again later.");
                            if(!response.IsSuccessStatusCode)throw new IOException("GitHub returned HTTP "+status+".");
                            if(response.Content.Headers.ContentLength>limit)throw new InvalidDataException("Response exceeds its size limit.");
                            using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false)){
                                byte[] buffer=new byte[65536];long total=0;int n,last=-1;
                                while((n=await input.ReadAsync(buffer,0,buffer.Length,deadline.Token).ConfigureAwait(false))>0){
                                    total+=n;if(total>limit || (expected>=0 && total>expected))throw new InvalidDataException("Oversized response.");
                                    await output.WriteAsync(buffer,0,n,deadline.Token).ConfigureAwait(false);
                                    if(expected>0 && progress!=null){int percent=(int)(100*total/expected);if(percent!=last){last=percent;progress(percent);}}
                                }
                                if(expected>=0 && total!=expected)throw new EndOfStreamException("Incomplete download.");
                            }
                            return true;
                        }
                    }
                }
                throw new IOException("Too many download redirects.");
            }
        }
        internal static async Task<PublicRelease> Latest(Version installed,CancellationToken token,HttpClient client=null){
            using(var data=new MemoryStream()){
                if(!await Transfer(client??Client,Api,data,1048576,-1,null,true,token).ConfigureAwait(false))return null;
                data.Position=0;return Parse(data,installed);
            }
        }
        internal static void VerifyChecksum(PublicRelease release,string text){
            string line=text.TrimEnd('\r','\n');
            if(line!=release.Package.digest.Substring(7)+"  "+release.Package.name)
                throw new InvalidDataException("Checksum and GitHub asset digest disagree.");
        }
        internal static async Task Download(PublicRelease release,string path,Action<int> progress,CancellationToken token,HttpClient client=null){
            using(var checksum=new MemoryStream()){
                await Transfer(client??Client,release.Checksum.browser_download_url,checksum,512,release.Checksum.size,null,false,token).ConfigureAwait(false);
                VerifyChecksum(release,Encoding.ASCII.GetString(checksum.ToArray()));
            }
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                await Transfer(client??Client,release.Package.browser_download_url,output,release.Package.size,release.Package.size,progress,false,token).ConfigureAwait(false);
                output.Position=0;if(Hash(output)!=release.Package.digest.Substring(7))throw new InvalidDataException("Package integrity check failed.");
                output.Flush(true);
            }
        }
    }
}
