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
 var f=am.LoadBundleFile(Path.GetFullPath($"data/.ABExt2/jp10067700/spine_{label}.cysp.unity3d"));
 var a=am.LoadAssetsFileFromBundle(f,0,false);
 var field=am.GetBaseField(a,a.file.GetAssetsOfType(AssetClassID.TextAsset).Single());
 var bytes=field["m_Script"].AsByteArray;
 return new SimpleMemoryStream(bytes);
}
var id=args[0];var modelId=args[1];var baseId=args[2];
var sd=am.LoadBundleFile(Path.GetFullPath($"data/.ABExt2/jp10067700/spine_sdnormal_{modelId}.unity3d"));
var sddata=am.LoadAssetsFileFromBundle(sd,0,false);
var atlasText=Encoding.UTF8.GetString(am.GetBaseField(sddata,sddata.file.GetAssetsOfType(AssetClassID.TextAsset).Single())["m_Script"].AsByteArray);
var atlas=new Atlas(new StringReader(atlasText),"",new NoneLoader());
var reader=new SkeletonBinary(new AtlasAttachmentLoader(atlas));
var sk=reader.ReadSkeletonDevisionCyspSkeleton(LoadFile(baseId+"_chara_base"));
if(args[3]!="none")reader.ReadSkeletonDevisionCyspAnimation(LoadFile(args[3]+"_common_battle"),sk);
reader.ReadSkeletonDevisionCyspAnimation(LoadFile(id+"_battle"),sk);
var skeleton=new Skeleton(sk);
Console.WriteLine(string.Join(", ",sk.Animations.Values.Select(a=>$"{a.Name}/{a.Duration*60:F0}")));
Console.WriteLine(string.Join(" ",skeleton.Bones.Select(b=>b.Data.Name)));
var stream=am.GetBaseField(sddata,sddata.file.GetAssetsOfType(AssetClassID.Texture2D).Single())["m_StreamData"];
sd.file.GetFileRange(1,out long addr,out long size);
sd.file.DataReader.Position=addr+(long)stream["offset"].AsULong;
var bytes=sd.file.DataReader.ReadBytes((int)stream["size"].AsUInt);
Console.WriteLine($"size={size}, data={bytes.Length}");
var model=new Dictionary<int,List<object>>();

var texture=am.GetBaseField(sddata,sddata.file.GetAssetsOfType(AssetClassID.Texture2D).Single());
var width=texture["m_Width"].AsInt;var height=texture["m_Height"].AsInt;
var format=texture["m_TextureFormat"].AsInt;
Console.WriteLine($"texture: {width}x{height} format {format}");
if(args.Length>4){
 var data=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,float[]>>(File.ReadAllText("round28/work/times.json"));
 foreach(var kv in data){
  if(!kv.Key.StartsWith(id+"_"))continue;
  var clip=sk.FindAnimation(kv.Key);
  if(clip==null) {Console.WriteLine("skip "+kv.Key);continue;}
  model.Clear();
  int i=0;
  foreach(float tau in kv.Value) {
   skeleton.SetToSetupPose();
   clip.Apply(skeleton,-1f,tau,false,null,1,MixPose.Setup,MixDirection.In);
   skeleton.UpdateWorldTransform();
   {
    var parts=model[i]=new List<object>();
    foreach(var slot in skeleton.DrawOrder){
      if(slot.A<0.35F)continue;
      if (slot.Attachment is RegionAttachment r){
       float[] v=new float[8]; r.ComputeWorldVertices(slot.Bone,v,0);
       parts.Add(new {s=slot.Data.Name,n=r.Name,v,t=new[]{0,1,2,2,3,0},uv=r.UVs});
      }else if(slot.Attachment is MeshAttachment m){
       float[] v=new float[m.WorldVerticesLength];m.ComputeWorldVertices(slot,v);
       parts.Add(new {s=slot.Data.Name,n=m.Name,v,t=m.Triangles,uv=m.UVs});
      }
    }
   }

   i++;
  }
  File.WriteAllText($"round28/work/{kv.Key}.json",System.Text.Json.JsonSerializer.Serialize(model));
 }
 File.WriteAllBytes($"round28/work/{id}.dxt",bytes);
 File.WriteAllText($"round28/work/{id}.json",System.Text.Json.JsonSerializer.Serialize(new{width,height,format}));
}
class NoneLoader:TextureLoader{
 public void Load(AtlasPage page,string path){}
 public void Unload(object t){}
}
