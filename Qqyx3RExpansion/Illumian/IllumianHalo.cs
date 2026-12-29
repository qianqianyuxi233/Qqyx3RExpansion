using HarmonyLib;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UI.ServiceWindow;
using Kingmaker.View;
using UnityEngine;
using UnityEngine.Rendering;
namespace Qqyx3RExpansion.Illumian;

// Purely visual: no game light source, physics, hitboxes, unit facts or save data.
public sealed class IllumianHalo:MonoBehaviour{
    UnitEntityData owner; Transform rotor,head; UnitEntityView world; bool doll; float check;
    readonly LineRenderer[] glyphs=new LineRenderer[6];
    static Material material;
    static readonly string[] shapes={"15 6 16 28 56 44 84","7 35 82 65 45 40 20","13 42 73 54 35 68 77","18 11 30 61 44 22 76","11 44 61 66 38 77","21 40 72 35 77 49"};
    static Material Mat(){if(material)return material;var shader=Shader.Find("Sprites/Default");if(!shader)return null;
        material=new Material(shader){name="Qqyx Illumian · illuminated ink",hideFlags=HideFlags.DontSave};return material;}
    internal static void Bind(GameObject go,UnitEntityData u,bool isDoll){
        if(!go)return;var h=go.GetComponent<IllumianHalo>();
        if(h){h.owner=u;h.doll=isDoll;return;}
        if(IllumianRace.Race==null || u?.Descriptor?.Progression?.Race!=IllumianRace.Race)return;
        h=go.AddComponent<IllumianHalo>();h.owner=u;h.doll=isDoll;h.world=isDoll?null:go.GetComponent<UnitEntityView>();
    }
    void Setup(){
        var mat=Mat();if(!mat)return;
        rotor=new GameObject("Qqyx · orbiting sigils").transform;rotor.SetParent(transform,false);rotor.gameObject.layer=gameObject.layer;
        var all=GetComponentsInChildren<Transform>(true);
        head=all.FirstOrDefault(t=>t.name.Equals("c_head",StringComparison.OrdinalIgnoreCase)) ??
            all.FirstOrDefault(t=>t.name.Equals("head",StringComparison.OrdinalIgnoreCase)||t.name.EndsWith(" Head",StringComparison.OrdinalIgnoreCase)||t.name.EndsWith("_Head",StringComparison.OrdinalIgnoreCase));
        for(int i=0;i<6;i++){
            float a=i*Mathf.PI/3;
            var go=new GameObject("Rune "+((Rune)i)); go.layer=gameObject.layer;
            var t=go.transform;t.SetParent(rotor,false);t.localPosition=new Vector3(.224f*Mathf.Cos(a),.016f*Mathf.Sin(2*a),.224f*Mathf.Sin(a));
            t.localRotation=Quaternion.Euler(0,90-a*Mathf.Rad2Deg,0);
            var lr=go.AddComponent<LineRenderer>();glyphs[i]=lr;lr.sharedMaterial=mat;lr.useWorldSpace=false;lr.numCornerVertices=2;lr.numCapVertices=2;lr.shadowCastingMode=ShadowCastingMode.Off;lr.receiveShadows=false;
            var pts=shapes[i].Split(' ').Select(n=>{int p=int.Parse(n);return new Vector3(((p/10)-4)*.0105f,(4-p%10)*.0135f,0);}).ToArray();
            lr.positionCount=pts.Length;lr.SetPositions(pts);
        }
    }
    void LateUpdate(){
        if(!rotor && owner!=null && IllumianRace.Active(owner))Setup();if(!rotor)return;
        bool visible=IllumianRace.Active(owner) && (doll || (world && world.IsVisible && owner.IsViewActive));
        if(rotor.gameObject.activeSelf!=visible)rotor.gameObject.SetActive(visible);
        if(!visible)return;
        // Follow an animated head without inheriting head tilts or mirroring.
        rotor.localPosition=head?transform.InverseTransformPoint(head.position)+Vector3.up*.24f:new Vector3(0,1.91f,0);
        rotor.localRotation=Quaternion.Euler(4,Time.unscaledTime*25f,0);
        if(Time.unscaledTime<check)return;check=Time.unscaledTime+.20f;
        for(int i=0;i<6;i++){bool power=IllumianRace.HasRune(owner,(Rune)i);var lr=glyphs[i];lr.startWidth=lr.endWidth=power?.0105f:.0055f;
            lr.startColor=lr.endColor=power?new Color(1f,.88f,.49f,.98f):new Color(.9f,.62f,.31f,.56f);}
    }
    void OnDestroy(){if(rotor)Destroy(rotor.gameObject);}
    [HarmonyPatch(typeof(UnitEntityView),"OnDidAttachToData")]
    static class Attach{static void Postfix(UnitEntityView __instance){Bind(__instance.gameObject,__instance.Data,false);}}
        [HarmonyPatch(typeof(DollRoom),"OnCharacterUpdated")]
    static class DollRebuild{static void Postfix(DollRoom __instance){var a=__instance.GetAvatar();if(a)Bind(a.gameObject,__instance.Unit,true);}}
    [HarmonyPatch(typeof(DollRoom),nameof(DollRoom.SetupInfo))]
    static class Doll{static void Postfix(DollRoom __instance){var a=__instance.GetAvatar();if(a)Bind(a.gameObject,__instance.Unit,true);}}
}