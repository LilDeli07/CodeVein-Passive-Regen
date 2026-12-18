using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Microsoft.Win32;

internal static class GameData {
    internal const string Archive = @"CodeVein\Content\Paks\pakchunk0-WindowsNoEditor_0_P.pak";
    internal const string ModFolder = @"CodeVein\Content\Paks\~Mods";
    const string Player = "CodeVein/Content/CppMigrationWork/Player/BP_Player.";
    internal const string Unsupported = "Unsupported game files. This release needs CODE VEIN 1.53.93354 for Windows (Steam).";
    public static bool IsGame(string root) {
        return !string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root,"CodeVein.exe")) && File.Exists(Path.Combine(root,Archive));
    }
    // Read local Steam library paths only. A manual selection is always available.
    internal static string InLibrary(string library) {
        if(string.IsNullOrWhiteSpace(library) || !Path.IsPathRooted(library))return null;
        string root=Path.GetFullPath(Path.Combine(library,@"steamapps\common\CODE VEIN"));
        return IsGame(root)?root:null;
    }
    internal static string InSteam(string home) {
        if(string.IsNullOrEmpty(home))return null;
        var first=InLibrary(home);
        if(first!=null)return first;
        string vdf=Path.Combine(home,@"steamapps\libraryfolders.vdf");
        if(!File.Exists(vdf) || new FileInfo(vdf).Length>2097152)return null;
        foreach(string line in File.ReadLines(vdf)) {
            var m=Regex.Match(line,"^\\s*\"path\"\\s*\"([^\"]+)\"",RegexOptions.IgnoreCase);
            if(!m.Success)continue;
            string root=InLibrary(m.Groups[1].Value.Replace(@"\\",@"\"));
            if(root!=null)return root;
        }
        return null;
    }
    public static string Find() {
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        if(IsGame(dir))return Path.GetFullPath(dir).TrimEnd('\\');
        try {
            var path=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
            var found=InSteam(path);
            if(found!=null)return found;
        }catch(Exception){}
        try {return InSteam(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));}
        catch(Exception){return null;}
    }
    static void Check(bool ok){if(!ok)throw new InvalidDataException(Unsupported);}
    static void Digest(byte[] bytes,string expected) {
        using(var sha=SHA256.Create())Check(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")==expected);
    }
    static string ReadName(BinaryReader reader){
        int n=reader.ReadInt32();
        Check(n!=0 && n>=-1024 && n<=2048);
        var bytes=reader.ReadBytes(n<0?-2*n:n);
        return (n<0?Encoding.Unicode:Encoding.UTF8).GetString(bytes).TrimEnd('\0');
    }
    // UE4 pak v4, unencrypted index. Decompress only the two verified player files.
    public static byte[] Load(string root) {
        if(!IsGame(root))throw new InvalidDataException("Select CodeVein.exe in the main CODE VEIN folder.");
        using(var f=File.Open(Path.Combine(root,Archive),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var archive=new BinaryReader(f)) {
            Check(f.Length>45);
            f.Position=f.Length-45;
            Check(archive.ReadByte()==0 && archive.ReadUInt32()==0x5A6F12E1 && archive.ReadUInt32()==4);
            var pos=archive.ReadInt64();var length=archive.ReadInt64();var hash=archive.ReadBytes(20);
            Check(length>0 && length<=16777216 && pos>0 && pos==f.Length-45-length);
            f.Position=pos;var index=archive.ReadBytes((int)length);
            using(var sha=SHA1.Create())Check(sha.ComputeHash(index).SequenceEqual(hash));
            var original=new byte[104252];
            int found=0;
            using(var r=new BinaryReader(new MemoryStream(index))){
                Check(ReadName(r)=="../../../");
                int entries=r.ReadInt32();
                Check(entries>0 && entries<=200000);
                for(int n=0;n<entries;n++){
                    var name=ReadName(r);
                    r.ReadInt64(); r.ReadInt64();
                    long raw=r.ReadInt64();
                    int method=r.ReadInt32();
                    r.BaseStream.Position+=20;
                    int blocks=method==0?0:r.ReadInt32();
                    Check(blocks>=0 && blocks<100000);
                    bool asset=name==Player+"uasset";
                    if(!asset && name!=Player+"uexp"){r.BaseStream.Position+=16L*blocks+5;continue;}
                    int size=asset?77548:26704, offset=asset?0:77548, bit=asset?1:2;
                    Check(raw==size && method==1 && blocks>0 && blocks<=8 && (found&bit)==0);
                    var ranges=new List<Tuple<long,int>>();
                    for(int i=0;i<blocks;i++){
                        long begin=r.ReadInt64(),end=r.ReadInt64();
                        Check(begin>0 && end>begin && end<=pos && end-begin>6 && end-begin<131072);
                        ranges.Add(Tuple.Create(begin,(int)(end-begin)));
                    }
                    Check(r.ReadByte()==0);
                    int blockSize=r.ReadInt32();
                    Check(blockSize>0 && blockSize<=131072);
                    int remaining=size;
                    foreach(var range in ranges){
                        f.Position=range.Item1;
                        var z=archive.ReadBytes(range.Item2);
                        Check(z.Length==range.Item2 && (z[0]&15)==8);
                        using(var df=new DeflateStream(new MemoryStream(z,2,z.Length-6),CompressionMode.Decompress)){
                            int need=Math.Min(remaining,blockSize);
                            Check(need>0);
                            while(need>0){
                                int read=df.Read(original,offset,need);
                                Check(read>0);offset+=read;remaining-=read;need-=read;
                            }
                            Check(df.ReadByte()==-1);
                        }
                    }
                    Check(remaining==0);found|=bit;
                    if(found==3)break;
                }
            }
            Check(found==3);
            Digest(original,"D232AC340F7A6B6C760A85C6AF5C5C36989460D3565EC8FEDB6AE596FAE88AEE");
            return original;
        }
    }
    // CVR1. Positive lengths copy a range from the local game. Negative lengths add new bytes.
    internal static byte[] Apply(string key,int length,byte[] source) {
        var result=new byte[length];
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(key+".delta"))
        using(var r=new BinaryReader(s)){
            Check(r.ReadUInt32()==0x31525643);
            int i=0;
            while(s.Position<s.Length){
                int n=r.ReadInt32();
                Check(n!=0 && n<=length-i && n>=i-length);
                if(n>0)Buffer.BlockCopy(source,r.ReadInt32(),result,i,n);
                else Check(r.Read(result,i,-n)==-n);
                i+=Math.Abs(n);
            }
            Check(i==length);
        }
        Digest(result,key=="same"?"393D344CA6672FABF3BB5B354B958D8806FD713010E855EE1320D26539A2F9FE":"B0446A1EFA8F4111CD02B7816AB20D6E1AD090A70707F192362DB7B18FBA7F57");
        return result;
    }
}
