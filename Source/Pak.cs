using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;

internal sealed class Rates {
    internal readonly decimal Hp, HpTime, Ichor, IchorTime;
    public Rates(decimal h, decimal ht, decimal i, decimal it) {
        if (!Valid(0,h) || !Valid(1,ht) || !Valid(2,i) || !Valid(3,it))
            throw new InvalidDataException("Values are outside the allowed range.");
        Hp=h; HpTime=ht; Ichor=i; IchorTime=it;
    }
    public static bool Valid(int k,decimal x) {
        return x>=Min(k) && x<=Max(k) && decimal.Round(x,k==2?0:1)==x;
    }
    public static decimal Min(int k) {return k%2==0?0m:0.1m;}
    public static decimal Max(int k) {return k%2==0?100m:600m;}
    public decimal[] All {get{return new[]{Hp,HpTime,Ichor,IchorTime};}}
    public static readonly Rates Default = new Rates(2,2,1,2);
    public bool Same(Rates r) {return r!=null && All.SequenceEqual(r.All);}
}

internal static partial class Pak {
    public const string FileName="PassiveRegen_HP_Ichor_P.pak";
    internal sealed class Layout {
        public readonly int Length;
        readonly int body,index,hash;
        readonly int[][] slots;
        byte[] original;
        public Layout(int length,int start,int idx,int hashPos,int[][] offsets) {
            Length=length;body=start;index=idx;hash=hashPos;slots=offsets;
        }
        public void Bind(string key,byte[] source){
            original=GameData.Apply(key,Length,source);
        }
        // Change only the rate constants, then update the UE4 entry and index hashes.
        public byte[] Build(Rates r) {
            var b=(byte[])original.Clone();
            var values=new[]{r.HpTime,r.IchorTime,r.Hp/100m,r.Ichor};
            for(int j=0;j<4;j++) foreach(var pos in slots[j])
                BitConverter.GetBytes((float)values[j]).CopyTo(b,pos);
            using (var sha=SHA1.Create()) {
                var h=sha.ComputeHash(b,body,index-body);
                h.CopyTo(b,body-25); h.CopyTo(b,hash);
                sha.ComputeHash(b,index,Length-45-index).CopyTo(b,Length-20);
            }
            return b;
        }
        decimal Value(byte[] b,int slot,int factor) {
            return decimal.Round((decimal)BitConverter.ToSingle(b,slots[slot][0])*factor,1);
        }
        public Rates Decode(byte[] b) {
            var t=Value(b,0,1);
            var r=new Rates(Value(b,2,100),t,Value(b,3,1),slots[1].Length==0?t:Value(b,1,1));
            // Only accept files that can be reproduced byte for byte.
            if(!Build(r).SequenceEqual(b))throw new InvalidDataException();
            return r;
        }
    }
    internal static byte[] Build(Rates r) {
        return (r.Hp>0 && r.Ichor>0 && r.HpTime==r.IchorTime?Shared:Dual).Build(r);
    }
    internal static Rates Decode(byte[] b) {
        try {
            if(b.Length==Shared.Length)return Shared.Decode(b);
            if(b.Length==Dual.Length)return Dual.Decode(b);
        }catch(OverflowException){}catch(InvalidDataException){}
        throw new InvalidDataException("Unrecognized mod file. No changes were made.");
    }
    public static bool Running() {
        try {return CheckRunning();}
        catch(InvalidOperationException){return true;}
        catch(System.ComponentModel.Win32Exception){return true;}
    }
    private static bool CheckRunning() {
        foreach(string name in new[]{"CodeVein","CodeVein-Win64-Shipping"}) {
            Process[] p=Process.GetProcessesByName(name);
            foreach(var proc in p)proc.Dispose();
            if(p.Length>0)return true;
        }
        return false;
    }
    public static byte[] Read(string path) {
        var file=new FileInfo(path);
        if (!file.Exists) throw new FileNotFoundException("Mod file not found. Select the game folder again.");
        if(file.Length!=Shared.Length && file.Length!=Dual.Length)throw new InvalidDataException("Unrecognized file version. No changes were made.");
        return File.ReadAllBytes(path);
    }
    public static void Initialize(string game) {
        byte[] source=GameData.Load(game);
        Shared.Bind("same",source);
        Dual.Bind("dual",source);
    }
    public static string Target(string game){return Path.Combine(game,GameData.ModFolder,FileName);}
    private static void CheckFile(string path) {
        if(Directory.Exists(path) || (File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0))
            throw new InvalidDataException("A linked file or folder is blocking installation. Check the mod folder.");
    }
    public static byte[] Save(string root,byte[] before,Rates r,Func<bool> running) {
        if(running())throw new InvalidDataException("Close CODE VEIN before saving.");
        Initialize(root);
        string path=Target(root),bak=path+".bak";
        CheckFile(path);CheckFile(bak);
        if(before!=null)Decode(before);
        if(before!=null && File.Exists(bak)){
            try{Decode(Read(bak));}
            catch(InvalidDataException){throw new InvalidDataException("Unknown backup. Move the existing .pak.bak file out of the mod folder first.");}
        }
        byte[] next=Build(r);
        if(!Decode(next).Same(r))throw new InvalidDataException("Could not verify the new settings.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool made=false;
        try {
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                made=true;fs.Write(next,0,next.Length);fs.Flush(true);
            }
            if (!Read(tmp).SequenceEqual(next)) throw new InvalidDataException("Could not verify the temporary file.");
            if(running())throw new InvalidDataException("Close CODE VEIN before saving.");
            if (File.Exists(path)!=(before!=null) || (before!=null && !Read(path).SequenceEqual(before)))
                throw new InvalidDataException("Mod file changed outside this window. Reopen the app and try again.");
            if(before!=null && next.SequenceEqual(before))return before;
            if(before==null) File.Move(tmp,path);
            else File.Replace(tmp,path,bak);
            if(!Read(path).SequenceEqual(next))throw new InvalidDataException("Could not verify the saved file. Reopen the app.");
            return next;
        } finally {if(made && File.Exists(tmp))File.Delete(tmp);}
    }
}
