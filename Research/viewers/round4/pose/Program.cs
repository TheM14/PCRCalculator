using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Spine;
using Elements;
using System.Text;
using System.Globalization;
using System.Linq;
CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
var am=new AssetsManager();
am.LoadClassPackage("engine3/classdata.tpk");
am.LoadClassDatabaseFromPackage("2021.3.21f1");
SimpleMemoryStream LoadFile(string label){
 var f=am.LoadBundleFile(Path.GetFullPath($"data/.ABExt2/jp10067700/spine_300404_{label}.cysp.unity3d"));
 var a=am.LoadAssetsFileFromBundle(f,0,false);
 var field=am.GetBaseField(a,a.file.GetAssetsOfType(AssetClassID.TextAsset).Single());
 var bytes=field["m_Script"].AsByteArray;
 return new SimpleMemoryStream(bytes);
}
var sd=am.LoadBundleFile(Path.GetFullPath("data/.ABExt2/jp10067700/spine_sdnormal_300404.unity3d"));
var sddata=am.LoadAssetsFileFromBundle(sd,0,false);
var atlasText=Encoding.UTF8.GetString(am.GetBaseField(sddata,sddata.file.GetAssetsOfType(AssetClassID.TextAsset).Single())["m_Script"].AsByteArray);
var atlas=new Atlas(new StringReader(atlasText),"",new NoneLoader());
var reader=new SkeletonBinary(new AtlasAttachmentLoader(atlas));
var sk=reader.ReadSkeletonDevisionCyspSkeleton(LoadFile("chara_base"));
reader.ReadSkeletonDevisionCyspAnimation(LoadFile("battle"),sk);
foreach(var clip in sk.Animations.Values) Console.WriteLine($"{clip.Name} {clip.Duration*60}");
var skeleton=new Skeleton(sk);
var stream=am.GetBaseField(sddata,sddata.file.GetAssetsOfType(AssetClassID.Texture2D).Single())["m_StreamData"];
sd.file.GetFileRange(1,out long addr,out long size);
sd.file.DataReader.Position=addr+(long)stream["offset"].AsULong;
var bytes=sd.file.DataReader.ReadBytes((int)stream["size"].AsUInt);
Console.WriteLine($"size={size}, data={bytes.Length}");
var model=new Dictionary<int,List<object>>();
Console.WriteLine(string.Join(" ",skeleton.Bones.Select(b=>b.Data.Name)));
if(args.Length>0){
 var clip=sk.FindAnimation(args[0]);
 using var writer=File.CreateText("round4/pose/bones.csv");
 writer.WriteLine("local,bone,x,y,angle,length");
 for(int i=0;i<=clip.Duration*60;i++){
   skeleton.SetToSetupPose();
   clip.Apply(skeleton,-1f,i/60f,false,null,1,MixPose.Setup,MixDirection.In);
   skeleton.UpdateWorldTransform();
   if(i>=136 && i<=164){
    var parts=model[i]=new List<object>();
    foreach(var slot in skeleton.DrawOrder){
      if (slot.Attachment is RegionAttachment r){
       float[] v=new float[8]; r.ComputeWorldVertices(slot.Bone,v,0);
       parts.Add(new {n=r.Name,v,t=new[]{0,1,2,2,3,0},uv=r.UVs});
      }else if(slot.Attachment is MeshAttachment m){
       float[] v=new float[m.WorldVerticesLength];m.ComputeWorldVertices(slot,v);
       parts.Add(new {n=m.Name,v,t=m.Triangles,uv=m.UVs});
      }
    }
   }
   foreach(var b in skeleton.Bones) writer.WriteLine($"{i},{b.Data.Name},{b.WorldX:F2},{b.WorldY:F2},{b.WorldRotationX:F2},{b.Data.Length:F2}");
 }
 if(args.Contains("--inspect")) Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {bytes,model}));
}
class NoneLoader:TextureLoader{
 public void Load(AtlasPage page,string path){}
 public void Unload(object t){}
}
