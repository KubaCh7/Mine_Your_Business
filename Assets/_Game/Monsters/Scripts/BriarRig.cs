using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static MineYourBusiness.Monsters.BriarCarver;

namespace MineYourBusiness.Monsters
{
    internal sealed partial class BriarRig
    {
        private static readonly int[] hats = { 0xc13e26,0xcd7827,0x467c79,0x9c294b,0x746299,0x77873e,0xaa4b2d };
        private static readonly int[] manes = { 0xa99982,0x59372a,0xc17b37,0x817772,0xd4c4a4 };
        private readonly Color ink = Dye(0x171218), bone = Dye(0xeee0bc);
        private readonly Color hide = Dye(0x493537), fur = Dye(0x30262b), skin = Dye(0xe49d73);
        private readonly Color glow = Dye(0xff9a35,1), spots = Dye(0xffdf9a,.12f);
        private readonly Color hat, beard;
        private readonly Transform root, hips, ribs, skull, jaw, cap, mask, muzzle, coat, mantle, whiskers, spores;
        private readonly Transform[] arms = new Transform[2], wrists = new Transform[2],
            thighs = new Transform[2], shins = new Transform[2], toes = new Transform[2], claws = new Transform[2],
            braids = new Transform[2];
        private readonly List<Mesh> meshes = new();
        private readonly Transform[] shell = new Transform[12];
        private readonly Vector3[] hinges = new Vector3[12];
        private readonly Transform pebble, dizziness;
        private readonly System.Random random;
        private readonly BriarSettings rules;
        private readonly MonsterFoley sound;
        private readonly float size, bias;
        private float Rand(float min,float max) => Lerp(min,max,(float)random.NextDouble());

        internal BriarRig(Transform parent,Material paint,BriarSettings settings,BriarRing.Gnome g)
        {
            rules = settings;
            sound = new MonsterFoley(settings.sounds);
            random = new System.Random(g.seed);
            size = Rand(.91f,1.08f);
            bias = Rand(-1,1);
            hat = Dye(hats[g.seed%hats.Length]);
            beard = Dye(manes[random.Next(manes.Length)]);
            var cloth = Color.Lerp(Dye(0x315557),hat,.24f);
            var brass = Dye(0xdaa540);
            var m = new BriarCarver();
            Transform Joint(string name,Transform owner,Vector3 position=default)
            {
                var joint = new GameObject(name).transform;
                joint.SetParent(owner,false);
                joint.localPosition = position;
                return joint;
            }
            void Bake(Transform t) => meshes.Add(m.Finish(t,paint));
            void Cap(Vector3 at,float r,float lean)
            {
                var q = Quaternion.Euler(0,0,lean);
                m.Profile(at,q,bone,1,8,new(0,-r,.23f*r),new(0,r*.5f,.14f*r),new(0,r*.7f,.42f*r));
                var p = at+q*Vector3.up*r*.65f;
                m.Profile(p,q,hat,1,12,new(0,-.23f*r,.03f),new(0,-.1f*r,r),
                    new(0,.17f*r,.93f*r),new(0,.56f*r,.64f*r),new(0,.72f*r,.002f));
                for (int j=0;j<5;j++)
                {
                    float a = j*2*PI/5;
                    m.Oval(p+q*new Vector3(Cos(a)*.76f,.38f,Sin(a)*.76f)*r,Vector3.one*r*.14f,spots,0,6);
                }
            }

            root = Joint("Briar "+g.seed,parent);
            root.SetPositionAndRotation(g.feet,Quaternion.Euler(0,g.yaw,0));
            hips = Joint("Pelvis",root);
            m.Oval(Vector3.zero,new(.37f,.32f,.31f),fur);
            Bake(hips);
            ribs = Joint("Spine",hips);
            m.Profile(Vector3.zero,Quaternion.identity,hide,.73f,18,new(0,-.12f,.18f),new(0,.2f,.32f),
                new(0,.48f,.42f),new(0,.81f,.63f),new(0,1.02f,.52f),new(0,1.22f,.19f));
            m.Oval(new(0,1,-.12f),new(.49f,.41f,.42f),fur);
            Bake(ribs);
            coat = Joint("Coat",ribs);
            m.Profile(Vector3.zero,Quaternion.identity,cloth,.88f,16,new(0,-.17f,.12f),
                new(0,-.15f,.64f),new(0,.33f,.57f),new(0,.61f,.65f),new(0,1,.62f),new(0,1.18f,.12f));
            m.Oval(new(0,.23f,0),new(.64f,.12f,.54f),ink);
            m.Oval(new(0,.23f,.54f),new(.105f,.084f,.032f),brass);
            Bake(coat);
            mantle = Joint("Hackles",ribs);
            // The same tunic splits at the seams. The belt stays cinched around the waist.
            m.Profile(Vector3.zero,Quaternion.identity,cloth,.91f,20,new(0,-.115f,.42f),
                new(0,.14f,.38f),new(0,.255f,.368f));
            m.Profile(Vector3.zero,Quaternion.identity,ink,.94f,20,new(0,.065f,.39f),
                new(0,.122f,.405f),new(0,.195f,.39f));
            m.Oval(new(0,.13f,.375f),new(.106f,.081f,.045f),brass);
            m.Oval(new(0,.13f,.412f),new(.059f,.042f,.017f),ink);
            for (int j=0;j<20;j++)
            {
                float a=j*PI*.1f;
                var p=new Vector3(Cos(a),0,Sin(a));
                m.Spike(.366f*p,.49f*p-Vector3.up*(.24f+.16f*Sin(j*7.7f)),.096f,cloth);
            }
            for (int i=0;i<36;i++)
            {
                float a = i*2.4f, y = Rand(.68f,1.23f);
                var p = new Vector3(Cos(a)*.47f,y,Sin(a)*.32f-.12f);
                m.Spike(p,p+new Vector3(Cos(a)*.32f,Rand(.1f,.53f),-.38f),.14f,i%3==0?hide:fur,.04f);
            }
            for (int s=-1;s<=1;s+=2)
            {
                m.Oval(new(.26f*s,.82f,.29f),new(.36f,.25f,.19f),hide,12*s);
                // Matted guard hairs follow the clavicle down towards the sternum.
                for (int j=0;j<68;j++)
                {
                    float x=Rand(.02f,.63f);
                    var p=new Vector3(x*s,.925f+x*.14f+Rand(-.09f,.09f),.396f-x*x*.31f);
                    m.Spike(p,p+new Vector3(s*(x-.35f)*.4f,Rand(-.32f,-.12f),Rand(.015f,.13f)),
                        Rand(.037f,.086f),j%4==0?hide:fur,.032f*s);
                }
                for (int j=0;j<5;j++)
                    m.Oval(new(.23f*s,.33f+j*.07f,.26f),new(.235f,.065f,.07f),j%2==0?hide:fur,26*s);
                for (int i=0;i<7;i++)
                    Cap(new(s*Rand(.36f,.65f),Rand(.93f,1.24f),Rand(-.36f,.16f)),Rand(.065f,.16f),-s*Rand(8,68));
            }
            // The heavy collar blends neck, shoulders and chest along the direction of growth.
            var pelt=new System.Random(g.seed^731);
            float Hair(float a,float b) => Lerp(a,b,(float)pelt.NextDouble());
            for(int j=0;j<460;j++)
            {
                float a=j*2.39996f, y=Hair(.58f,1.228f);
                var normal=new Vector3(Cos(a),0,Sin(a));
                var p=new Vector3(.555f*normal.x,y,.438f*normal.z-.02f);
                var tip=p+normal*Hair(.054f,.176f)+new Vector3(.078f*Cos(a),Hair(-.37f,-.145f),-.083f);
                var tint=Color.Lerp(fur,Dye(0x847465),Hair(.04f,.78f)*Max(.25f,normal.z));
                m.Lock(p,tip,normal,Hair(.026f,.082f),tint);
            }
            Bake(mantle);
            skull = Joint("Neck",ribs);
            mask = Joint("Garden face",skull);
            m.Oval(Vector3.zero,new(.465f,.46f,.43f),skin,0,20);
            for (int s=-1;s<=1;s+=2)
            {
                m.Oval(new(s*.17f,.05f,.394f),new(.052f,.078f,.044f),ink);
                m.Oval(new(s*.16f,.08f,.434f),Vector3.one*.013f,bone,0,6);
                m.Oval(new(s*.19f,.15f,.39f),new(.15f,.046f,.06f),beard,s*16);
                m.Oval(new(s*.42f,-.03f,0),new(.11f,.17f,.106f),skin,-25*s);
            }
            m.Oval(new(0,-.035f,.46f),new(Rand(.125f,.19f),.14f,.155f),Dye(0xcf674d));
            Bake(mask);
            whiskers = Joint("Beard",skull);
            float length = Rand(.42f,.74f);
            for (int i=0;i<30;i++)
            {
                float x=Rand(-.37f,.37f), z=.405f-x*x;
                var p = new Vector3(x,-.2f+Abs(x)*.25f,z);
                m.Spike(p,new(x*.72f+Rand(-.076f,.076f),-length+Abs(x)*.55f+Rand(-.11f,.05f),z+.06f),
                    Rand(.055f,.104f),beard,Rand(-.06f,.06f));
            }
            for (int s=-1;s<=1;s+=2) m.Oval(new(.145f*s,-.165f,.451f),new(.2f,.088f,.1f),beard,-15*s);
            Bake(whiskers);
            cap = Joint("Bent cap",skull);
            m.Profile(Vector3.zero,Quaternion.identity,hat,1,20,new(0,.15f,.02f),new(0,.145f,.5f),
                new(0,.24f,.52f),new(0,.33f,.44f),new(bias*.11f,.65f,.29f),
                new(bias*.33f,.85f,.165f),new(.5f*bias,.99f,.006f));
            for (int j=0;j<19;j++)
            {
                float a=j*2.4f,h=Rand(.28f,.65f),r=.6f-.49f*h;
                m.Oval(new(Cos(a)*r+bias*(h-.29f)*.3f,h,Sin(a)*r),Vector3.one*Rand(.021f,.06f),spots,0,8);
            }
            for (int j=0;j<4;j++) Cap(new(-.39f,.35f,Rand(-.18f,.18f)),Rand(.06f,.135f),Rand(18,65));
            Bake(cap);

            muzzle = Joint("Split skull",skull);
// The wolf uses its own colour variation, independent of the garden face.
            var sable=Color.Lerp(Dye(0x30292b),Dye(0x594e45),bias*.5f+.5f);
            var silver=Color.Lerp(Dye(0x74675b),Dye(0xa19783),bias*.5f+.5f);
            var soot=Dye(0x1a1618);
            var lip=Dye(0x211218);
            var mouth=Dye(0x390e19);
            var ivory=Dye(0xdfc79c);
            var nose=Dye(0x17151a);
            m.Snout(sable,soot,new(-.39f,0,.01f,.01f),new(-.26f,.03f,.32f,.3f),
                new(-.07f,.04f,.415f,.384f),new(.12f,.048f,.387f,.36f),
                new(.255f,.047f,.336f,.293f),new(.34f,.03f,.255f,.234f),
                new(.419f,.008f,.19f,.17f),new(.56f,-.027f,.156f,.139f),
                new(.74f,-.064f,.15f,.107f),new(.855f,-.06f,.084f,.064f));
            m.Snout(lip,mouth,new(.18f,-.15f,.12f,.03f),new(.35f,-.157f,.217f,.07f),
                new(.53f,-.165f,.182f,.049f),new(.7f,-.168f,.163f,.055f),
                new(.808f,-.163f,.111f,.04f),new(.839f,-.15f,.01f,.01f));
            m.Oval(new(0,-.238f,.264f),new(.195f,.194f,.112f),mouth);
            // Flatten the nose bridge. Raised outer wings frame the inset nostrils.
            m.Snout(nose,ink,new(.736f,-.042f,.096f,.055f),new(.795f,-.034f,.133f,.074f),
                new(.869f,-.041f,.12f,.075f),new(.896f,-.047f,.088f,.061f),
                new(.903f,-.047f,.004f,.003f));
            m.Oval(new(0,-.124f,.837f),new(.009f,.052f,.015f),ink);
            for (int s=-1;s<=1;s+=2)
            {
                m.Oval(new(.067f*s,-.038f,.891f),new(.037f,.021f,.012f),Dye(0x050405),22*s);
                m.Oval(new(.077f*s,-.009f,.882f),new(.036f,.009f,.009f),Dye(0x51474a),17*s);
                m.Oval(new(.1f*s,-.111f,.673f),new(.091f,.081f,.163f),silver,-17*s,16);
                for(int j=0;j<12;j++)
                {
                    float z=.589f+.05f*(j%4), y=-.119f-.018f*(j/4);
                    var p=new Vector3(s*(.19f-.004f*(j/4)-.6f*(z-.67f)*(z-.67f)),y,z);
                    m.Oval(p,Vector3.one*.008f,ink,0,6);
                    if(j%3==0) m.Spike(p,p+new Vector3(.21f*s,-.068f,-.115f),.003f,silver);
                }
                m.Spike(new(.19f*s,-.126f,.347f),new(.141f*s,-.424f,.227f),.044f,mouth);
                // Folded ear rim, dark concha, guard hairs and a swept cheek ruff.
                m.Profile(new(.304f*s,.122f,-.082f),Quaternion.Euler(-14,0,-18*s),sable,.55f,14,
                    new(0,0,.167f),new(.032f*s,.2f,.15f),new(.013f*s,.431f,.077f),new(0,.594f,.004f));
                m.Profile(new(.315f*s,.21f,.01f),Quaternion.Euler(-17,0,-18*s),Dye(0x47262a),.32f,12,
                    new(0,0,.081f),new(.014f*s,.116f,.102f),new(0,.32f,.04f),new(0,.394f,.002f));
                for(int j=0;j<16;j++)
                {
                    var p=new Vector3(s*Rand(.278f,.468f),Rand(.14f,.29f),Rand(.018f,.068f));
                    m.Lock(p,p+new Vector3(s*.056f,Rand(.07f,.18f),-.07f),Vector3.forward,.018f,silver);
                }
                for(int j=0;j<94;j++)
                {
                    float y=Rand(-.198f,.214f), z=Rand(-.08f,.3f);
                    float x=.37f-.62f*z*z-.7f*y*y;
                    var p=new Vector3(s*x,y,z);
                    var outwards=new Vector3(.63f*s,0,.75f);
                    m.Lock(p,p+new Vector3(s*Rand(.083f,.213f),Rand(-.237f,-.063f)+y*.38f,-.141f),
                        outwards,Rand(.021f,.065f),Color.Lerp(sable,y<.06f?silver:soot,Rand(.1f,.9f)));
                }
                // The orbit sits behind the brow and the bridge. Only the iris reflects the lamp.
                m.Oval(new(.206f*s,.069f,.322f),new(.139f,.096f,.064f),soot,19*s);
                m.Oval(new(.203f*s,.075f,.374f),new(.079f,.036f,.025f),ink,19*s);
                m.Oval(new(.194f*s,.075f,.394f),new(.033f,.027f,.014f),Dye(0xf19a2e,.63f),13*s);
                m.Oval(new(.193f*s,.076f,.408f),new(.016f,.019f,.007f),ink,0,10);
                m.Oval(new(.185f*s,.085f,.415f),Vector3.one*.006f,Dye(0xffedbb,.85f),0,8);
                m.Oval(new(.207f*s,.157f,.325f),new(.169f,.058f,.086f),sable,19*s);
                for(int j=0;j<28;j++)
                {
                    float t=Rand(0,1);
                    var p=new Vector3(s*(.077f+.17f*t),.105f+.062f*t+Rand(0,.04f),.406f-.041f*t);
                    m.Lock(p,p+new Vector3(s*Rand(.06f,.124f),.052f,-.068f),
                        Vector3.forward,.019f,Color.Lerp(silver,sable,Rand(.34f,1)));
                }
                // Premolars sit behind the curved canines. Short incisors follow the arch.
                for(int j=0;j<5;j++)
                {
                    var p=new Vector3(s*(.19f-.008f*j),-.186f,.372f+.054f*j);
                    m.Spike(p,p+new Vector3(-s*.012f,-.076f-.017f*(j%2),-.014f),.027f,ivory);
                }
                m.Profile(new(.137f*s,-.183f,.679f),Quaternion.Euler(180,90,0),ivory,.82f,12,
                    new(0,0,.043f),new(.003f,.075f,.036f),new(.022f,.147f,.019f),new(.055f,.205f,.001f));
                for(int j=0;j<3;j++)
                {
                    var p=new Vector3(s*(.021f+.039f*j),-.187f,.793f-.012f*j);
                    m.Spike(p,p+new Vector3(-s*.003f,-.061f-.009f*j,.004f),.022f,ivory);
                }
            }
            Bake(muzzle);
            jaw = Joint("Mandible",skull,new(0,-.144f,.137f));
            m.Snout(soot,sable,new(0,-.087f,.142f,.072f),new(.146f,-.106f,.183f,.114f),
                new(.39f,-.132f,.144f,.079f),new(.554f,-.123f,.13f,.073f),new(.645f,-.119f,.071f,.054f),
                new(.66f,-.118f,.004f,.003f));
            m.Oval(new(0,-.077f,.33f),new(.167f,.038f,.308f),Dye(0x632730));
            m.Oval(new(0,-.045f,.32f),new(.107f,.035f,.255f),Dye(0x9a4040));
            for (int s=-1;s<=1;s+=2)
            {
                for (int j=0;j<6;j++)
                {
                    var p=new Vector3(s*(.155f-j*.008f),-.084f,.198f+.054f*j);
                    m.Spike(p,p+new Vector3(.009f*s,.071f,.014f),.024f,ivory);
                }
                m.Spike(new(.116f*s,-.102f,.554f),new(.124f*s,.059f,.567f),.035f,ivory,.009f*s);
                for(int j=0;j<3;j++)
                    m.Spike(new(s*(.017f+.033f*j),-.098f,.609f),new(s*(.017f+.034f*j),-.027f,.616f),.017f,ivory);
            }
            Bake(jaw);
            upperHull=Sections(muzzle);
            lowerHull=Sections(jaw);

            for (int i=0;i<2;i++)
            {
                int s=i*2-1;
                braids[i] = Joint("Plait",skull,new(.292f*s,-.14f,.326f));
                for (int k=0;k<8;k++)
                {
                    float w=.094f-.004f*k;
                    for (int side=-1;side<=1;side+=2)
                        m.Oval(new(side*w*.39f,-k*.078f,.033f*(k%2)),new(w*.73f,.115f,w),
                            beard,side*36,10);
                }
                m.Oval(new(0,-.62f,.01f),new(.097f,.069f,.096f),brass);
                for (int j=-2;j<=2;j++)
                    m.Spike(new(j*.016f,-.65f,.015f),new(j*.046f,-.864f+.042f*Abs(j),.075f),.043f,beard);
                Bake(braids[i]);
                thighs[i] = Joint("Haunch",hips,new(s*.235f,0,0));
                m.Oval(new(0,-.23f,0),new(.214f,.39f,.239f),fur);
                Bake(thighs[i]);
                shins[i] = Joint("Hock",thighs[i],new(0,-.54f,0));
                m.Oval(new(0,-.22f,-.035f),new(.148f,.34f,.16f),hide);
                Bake(shins[i]);
                toes[i] = Joint("Paw",shins[i],new(0,-.51f,0));
                m.Oval(new(0,0,.088f),new(.17f,.137f,.266f),ink);
                for (int j=-1;j<2;j++) m.Spike(new(.079f*j,0,.235f),new(.09f*j,-.08f,.427f),.05f,bone);
                Bake(toes[i]);
                arms[i] = Joint("Shoulder",ribs,new(.598f*s,.91f,0));
                m.Oval(new(0,-.21f,0),new(.235f,.444f,.249f),fur);
                m.Oval(new(0,-.3f,.095f),new(.19f,.286f,.181f),hide);
                Bake(arms[i]);
                wrists[i] = Joint("Elbow",arms[i],new(0,-.56f,0));
                m.Oval(new(0,-.23f,0),new(.177f,.375f,.184f),hide);
                for (int k=0;k<22;k++)
                {
                    float a=k*2.4f;
                    var p=new Vector3(.149f*Cos(a),Rand(-.31f,-.08f),.146f*Sin(a));
                    m.Spike(p,p+new Vector3(.095f*Cos(a),Rand(-.32f,-.12f),.085f*Sin(a)),.067f,fur);
                }
                for (int k=0;k<3;k++) Cap(new(.15f*s,-.11f*k,.055f),Rand(.038f,.093f),-s*63);
                m.Oval(new(0,-.56f,.038f),new(.165f,.192f,.11f),fur);
                Bake(wrists[i]);
                claws[i] = Joint("Fingers",wrists[i],new(0,-.625f,0));
                for (int j=0;j<5;j++)
                {
                    float x=(j-2)*.069f,y=-.29f+Abs(j-2)*.048f;
                    var tip = new Vector3(x*1.35f,y,.13f);
                    m.Spike(new(x,0,.03f),tip,.065f,hide,.019f);
                    m.Spike(tip+Vector3.up*.052f,tip+new Vector3(-s*.03f,-.18f,.141f),.046f,bone,-.04f);
                }
                Bake(claws[i]);
            }
            // Divide the original skin and coat along jagged seams. The fragments
            // exactly tile the old silhouette before the hinges open.
            void Divide(Transform source,int first,int count)
            {
                var original=source.GetComponent<MeshFilter>().sharedMesh;
                var points=original.vertices;
                var triangles=original.triangles;
                var sections=new List<int>[count];
                for(int k=0;k<count;k++) sections[k]=new List<int>();
                for(int k=0;k<triangles.Length;k+=3)
                {
                    var p=(points[triangles[k]]+points[triangles[k+1]]+points[triangles[k+2]])/3;
                    float angle=Atan2(p.z,p.x)+.14f*Sin(p.y*21);
                    int slot=FloorToInt(Repeat(angle/(2*PI),1)*count)%count;
                    for(int n=0;n<3;n++) sections[slot].Add(triangles[k+n]);
                }
                for(int k=0;k<count;k++)
                {
                    int j=first+k;
                    var part=Joint("Torn "+source.name+" "+k,source.parent);
                    shell[j]=part;
                    var mesh=Object.Instantiate(original);
                    mesh.triangles=sections[k].ToArray();
                    var pivot=Vector3.zero;
                    foreach(int index in sections[k]) pivot+=points[index];
                    pivot/=Max(1,sections[k].Count);
                    hinges[j]=pivot;
                    var local=mesh.vertices;
                    for(int n=0;n<local.Length;n++) local[n]-=pivot;
                    mesh.vertices=local;
                    mesh.RecalculateBounds();
                    meshes.Add(mesh);
                    part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                    part.gameObject.AddComponent<MeshRenderer>().sharedMaterial=paint;
                    part.gameObject.SetActive(false);
                }
            }
            Divide(mask,0,4);
            Divide(coat,4,8);
            pebble=Joint("Helper stone",parent);
            m.Oval(Vector3.zero,new(.055f,.042f,.047f),Dye(0x858277),0,8);
            Bake(pebble);
            pebble.gameObject.SetActive(false);
            dizziness=Joint("Dizzy motes",root);
            for(int j=0;j<5;j++)
            {
                float a=j*PI*.4f;
                m.Oval(new(.38f*Cos(a),0,.38f*Sin(a)),Vector3.one*.026f,spots,0,6);
            }
            Bake(dizziness);
            dizziness.gameObject.SetActive(false);
            // Two widening spirals shed from the cap as the spine unfolds.
            spores = Joint("Spore cloud",root);
            for (int j=0;j<90;j++)
            {
                float h = Rand(-.76f,.86f), a = h*4+j*PI+Rand(-.68f,.68f);
                float r = Rand(.41f,1.3f);
                m.Oval(new(r*Cos(a),h,r*Sin(a)),Vector3.one*Rand(.003f,.019f),j%3==0?glow:spots,0,6);
            }
            Bake(spores);
            spores.gameObject.SetActive(false);
        }

        internal void Dispose()
        {
            sound.Clear();
            foreach (var mesh in meshes) Object.Destroy(mesh);
            Object.Destroy(root.gameObject);
            Object.Destroy(pebble.gameObject);
        }
    }
}
