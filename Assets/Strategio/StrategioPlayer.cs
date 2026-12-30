#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.Rendering;

namespace Strategio
{
    [RequireComponent(typeof(Camera),typeof(AudioSource))]
    public sealed class StrategioPlayer : MonoBehaviour
    {
        const string Pref="Strategio.Table.V1";
        Table table;
        Canvas canvas;
        readonly InputFrame input=new InputFrame();
        readonly AudioClip[] clips=new AudioClip[3];
        Mesh mesh;
        Texture2D sheet;
        Material material;
        int capacity;
        const MeshUpdateFlags Flags=MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices;

        void Awake()
        {
            canvas=new Canvas(Resources.Load<TextAsset>("Type").bytes);
            sheet=new Texture2D(Canvas.AtlasSize,Canvas.AtlasSize,TextureFormat.R8,3,true);
            sheet.SetPixelData(canvas.Atlas,0);
            sheet.filterMode=FilterMode.Trilinear;
            sheet.wrapMode=TextureWrapMode.Clamp;
            sheet.mipMapBias=-.55f;
            sheet.Apply(true,true);
            material=new Material(Resources.Load<Shader>("TableShader"));
            material.SetTexture("_Glyphs",sheet);
            mesh=new Mesh { name="Strategio tabletop" };
            mesh.MarkDynamic();

            var source=GetComponent<AudioSource>();
            for(int i=0;i<clips.Length;i++)
            {
                float[] data=Clacks.Samples(i);
                clips[i]=AudioClip.Create("Tile impact",data.Length,1,Clacks.Rate,false);
                clips[i].SetData(data,0);
            }
            table=new Table(canvas);
            table.Restore(PlayerPrefs.GetString(Pref,""));
            table.SaveSettings=Save;
            table.ToggleFullscreen=()=>Screen.fullScreen=!Screen.fullScreen;
            table.Effect=i=>source.PlayOneShot(clips[i]);
            Application.targetFrameRate=60;
        }
        void Save() { PlayerPrefs.SetString(Pref,table.Settings());PlayerPrefs.Save(); }

        static readonly (KeyCode key,string label)[] Keys={
            (KeyCode.Return,"Enter"),(KeyCode.KeypadEnter,"Enter"),(KeyCode.Escape,"Escape"),
            (KeyCode.Tab,"Tab"),(KeyCode.Backspace,"Backspace"),(KeyCode.F1,"F1"),
            (KeyCode.F8,"F8"),(KeyCode.F11,"F11"),(KeyCode.LeftArrow,"Left"),(KeyCode.RightArrow,"Right"),
            (KeyCode.UpArrow,"Up"),(KeyCode.DownArrow,"Down"),(KeyCode.PageUp,"PageUp"),(KeyCode.PageDown,"PageDown"),
            (KeyCode.Minus,"Minus"),(KeyCode.Equals,"Plus")
        };
        void Update()
        {
            if(Screen.width<1||Screen.height<1) return;
            input.X=Input.mousePosition.x;
            input.Y=Screen.height-Input.mousePosition.y;
            input.Click=Input.GetMouseButtonDown(0);
            input.Held=Input.GetMouseButton(0);
            input.Middle=Input.GetMouseButton(2);
            input.RightClick=Input.GetMouseButtonDown(1);
            input.Wheel=Input.mouseScrollDelta.y;
            input.Text=Input.inputString;
            if(input.Text.Length>0) input.Key=input.Text.Substring(0,1).ToUpperInvariant();
            foreach(var pair in Keys) if(Input.GetKeyDown(pair.key)) input.Key=pair.label;
            if((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.Z)) input.Key="";
            table.Frame(Screen.width,Screen.height,Time.unscaledTime,input);

            if(canvas.Count>capacity)
            {
                capacity=canvas.Vertices.Length;
                mesh.SetVertexBufferParams(capacity,
                    new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,4),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord2,VertexAttributeFormat.Float32,4));
                mesh.SetIndexBufferParams(capacity,IndexFormat.UInt32);
                var indices=new int[capacity];
                for(int i=0;i<indices.Length;i++)indices[i]=i;
                mesh.SetIndexBufferData(indices,0,0,capacity,Flags);
                mesh.subMeshCount=1;
                mesh.bounds=new Bounds(Vector3.zero,Vector3.one*4);
            }
            mesh.SetVertexBufferData(canvas.Vertices,0,0,canvas.Count,0,Flags);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,canvas.Count,MeshTopology.Triangles){vertexCount=canvas.Count},Flags);
        }
        void OnPostRender()
        {
            if(capacity>0 && material.SetPass(0)) Graphics.DrawMeshNow(mesh,Matrix4x4.identity);
        }
        void OnDestroy()
        {
            if(table!=null) Save();
            Destroy(mesh); Destroy(material); Destroy(sheet);
            foreach(var clip in clips) Destroy(clip);
        }
    }
}
#endif
