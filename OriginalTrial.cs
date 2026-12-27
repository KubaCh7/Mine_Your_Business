#if ANTEK_POLIGON
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Unity.Netcode;
using MineYourBusiness.Player;
using MineYourBusiness.Player.Fakes;
using MineYourBusiness.Monsters;
using MineYourBusiness.Core;
using UnityEngine.AI;
using System.Collections;
using System.Linq;
using System.IO;
using System;
using V=UnityEngine.Vector3;

[DefaultExecutionOrder(10000)]
public class AntekTrial:MonoBehaviour
{
    static bool Has(string x)=> Environment.GetCommandLineArgs().Contains(x);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if(Has("-trial") || Has("-peer") || Has("-listen")) new GameObject("Trial").AddComponent<AntekTrial>();
    }
    int errors;
    Keyboard kb;
    Transform t;
    CharacterController body;
    void Check(bool success,string text)
    {
        Debug.Log("PROBE "+(success?"OK ":"FAIL ")+text);
        if(!success) errors++;
    }
    void Exit()
    {
        Debug.Log("PROBE FINISHED "+errors);
        #if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(errors==0?0:1);
        #else
        Application.Quit(errors==0?0:1);
        #endif
    }
    int soundCount;
    int mostChips,firstChips;
    bool gritHeard;
    float maxSound;
    float firstSound, lastSound;
    bool heard;
    System.Collections.Generic.HashSet<int> instances=new();
    void Update()
    {
        foreach(var src in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)){
            if(!src.clip || src.clip.name!="OreImpact" || src.name=="Wall reflection")continue;
            if(src.name=="Grit"){gritHeard|=src.isPlaying;continue;}
            heard |= src.isPlaying;
            if(!instances.Add(src.GetInstanceID()))continue;
            soundCount++;
            int amount=src.GetComponent<ParticleSystem>().particleCount;
            mostChips=Math.Max(mostChips,amount);
            maxSound=Mathf.Max(maxSound,src.volume);
            if(soundCount==1)firstChips=amount;
            Debug.Log("PROBE chips "+amount);
            lastSound=src.volume;
            if(soundCount==1)firstSound=src.volume;
            Debug.Log("PROBE impact source "+src.transform.position+" loudness "+src.volume+" pitch "+src.pitch);
        }
        if(Time.realtimeSinceStartup>100){ errors++;Exit(); }
    }
    void At(float x,float z,float y=.02f)
    {
        body.enabled=false;
        t.SetPositionAndRotation(new V(x,y,z),Quaternion.identity);
        body.enabled=true;
        Physics.SyncTransforms();
    }
    IEnumerator Keys(int n,params Key[] keys)
    {
        for(int i=0;i<n;i++) {
            InputSystem.QueueStateEvent(kb,new KeyboardState(keys));
            yield return null;
        }
    }
    string frame,pose;
    bool measure;
    void LateUpdate(){
        if(frame!=null){Shot(frame,Camera.main);frame=null;}
        if(pose!=null){Shot(pose,Camera.main);pose=null;}
        if(measure){
            measure=false;
            var hands=t.GetComponentInChildren<FirstPersonRig>().transform.Find("Hands");
            var axe=hands.Find("Hand_R/Pickaxe");
            var pixel=Camera.main.WorldToViewportPoint(axe.TransformPoint(new V(0,.265f,.315f)));
            Debug.Log("PROBE tip at "+pixel.ToString("F4"));
            Check(Mathf.Abs(.5f-pixel.x)<.015f && Mathf.Abs(.5f-pixel.y)<.022f,"tip centered");
            foreach(string name in new[]{"Hand_R","Hand_L"}){
                var palm=hands.Find(name).TransformPoint(new V(0,-.012f,.056f));
                var rel=axe.InverseTransformPoint(palm);
                Check(Mathf.Abs(rel.x)+Mathf.Abs(rel.z)<.001f,name+" grip "+rel);
            }
        }
    }
    void Shot(string name,Camera cam)
    {
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var rt=new RenderTexture(1280,720,24);
        var old=RenderTexture.active;
        cam.targetTexture=rt;
        cam.Render();
        cam.Render();
        RenderTexture.active=rt;
        var img=new Texture2D(1280,720,TextureFormat.RGB24,false);
        img.ReadPixels(new Rect(0,0,1280,720),0,0);
        img.Apply();
        File.WriteAllBytes(name+".png",img.EncodeToPNG());
        RenderTexture.active=old;
        cam.targetTexture=null;
        rt.Release();
        Destroy(img); Destroy(rt);
    }
    IEnumerator Lure(MonsterAI beast,bool peer,bool remote,Mouse mouse)
    {
        if(!remote)Time.captureFramerate=60;
        if(remote)for(int i=0;i<600 && PlayerRegistry.All.Count<2;i++)yield return null;
        bool actor=!remote || peer;
        int breaks=0,swings=0;NoiseInfo sound=default;
        GameEvents.NoiseMade+=n=>{if(n.Kind==NoiseKind.ItemDrop && n.Radius>=18){breaks++;sound=n;}if(n.Kind==NoiseKind.Mining)swings++;};
        var carry=t.GetComponent<PlayerCarry>();
        var jars=FindObjectsByType<NoiseLure>(FindObjectsSortMode.None).Where(jarItem=>!jarItem.IsDrink).ToArray();
        Check(jars.Length==3 && jars.All(j=>j.IsSpawned),"shared 3 jars "+jars.Length);
        if(jars.Length!=3)yield break;
        var jar=jars.OrderBy(j=>j.transform.position.x).First();
        if(actor)At(.65f,-7);
        yield return Keys(24);
        if(actor)InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(0,-450));
        yield return Keys(15);
        if(actor)yield return Keys(3,Key.E);
        yield return Keys(24);
        var owner=FindObjectsByType<PlayerCarry>(FindObjectsSortMode.None).FirstOrDefault(c=>c.Lure==jar);
        Check(owner && (actor?carry.Lure==jar:!carry.Occupied),"shared pickup "+(bool)owner+" aim "+Camera.main.transform.forward);
        if(actor)InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(0,450));
        yield return Keys(18);
        if(actor)InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left,true));
        yield return Keys(4);
        if(actor)InputSystem.QueueStateEvent(mouse,new MouseState());
        bool flying=false,burst=false,audible=false;float far=-100;
        var origin=beast.transform.position;
        for(int i=0;i<125;i++){
            if(jar && jar.InFlight){
                flying=true;far=Mathf.Max(far,jar.Visual.position.z);
                if(!peer)jar.ServerInteract(owner?owner.OwnerClientId:0);
            }
            if(i%3==0)foreach(var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)){
                if(a.name!="Ceramic burst")continue;
                burst|=a.GetComponent<ParticleSystem>().particleCount>0;
                audible|=a.clip && a.clip.name=="Rattle" && (remote||a.isPlaying);
            }
            yield return null;
        }
        Check(flying && far>2,"shared ballistic flight "+far);
        Check(!carry.Occupied && !jar && FindObjectsByType<NoiseLure>(FindObjectsSortMode.None).Where(jarItem=>!jarItem.IsDrink).ToArray().Length==2,"shared consumed once");
        Check(burst && audible,"shared debris "+burst+" sound "+audible);
        if(!peer){
            Check(swings==0 && breaks==1 && owner && sound.SourceClientId==owner.OwnerClientId,"shared single noise "+breaks+" "+sound.Position);
            Check(V.Distance(beast.transform.position,sound.Position)<V.Distance(origin,sound.Position)-.5f,"shared diverted "+beast.transform.position+" "+beast.State);
        }
        if(!remote){
            var next=FindObjectsByType<NoiseLure>(FindObjectsSortMode.None).Where(jarItem=>!jarItem.IsDrink).ToArray().OrderBy(j=>j.transform.position.x).First();
            At(next.transform.position.x,-7);
            yield return Keys(10);
            next.ServerInteract(carry.OwnerClientId);
            Check(carry.Lure==next,"second pickup");
            carry.ServerReleaseCargo();
            Check(!carry.Occupied && next.GetComponent<Collider>().enabled,"unused restored on release");
            next.ServerInteract(carry.OwnerClientId);
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position=t.position+V.forward*1.1f+V.up;
            wall.transform.localScale=new V(2,3,.08f);
            Physics.SyncTransforms();
            next.Throw(carry,Camera.main.transform.position,V.forward);
            yield return Keys(30);
            Check(!next && breaks==2 && sound.Position.z<-5.9f && sound.Position.z>-6.3f,"wall hit "+sound.Position);
        }
        if(remote && !peer)for(int i=0;i<360 && PlayerRegistry.All.Count>1;i++)yield return null;
    }

    IEnumerator Mic(MonsterAI beast,bool peer,bool remote)
    {
        var sender=t.GetComponent<PlayerVoice>();
        var meter=new FakeMicrophone.Meter();
        int reports=0;
        NoiseInfo last=default;
        GameEvents.NoiseMade+=n=>{if(n.Kind==NoiseKind.Voice){reports++;last=n;}};
        Check(FindFirstObjectByType<FakeMicrophone>() && sender && sender.CanReport,"mic owner relay");
        if(remote){
            for(int i=0;i<600 && PlayerRegistry.All.Count<2;i++)yield return null;
            Check(PlayerRegistry.All.Count==2,"network registry");
            var other=FindObjectsByType<PlayerVoice>(FindObjectsSortMode.None).First(p=>!p.IsOwner);
            Check(!other.CanReport,"shared owner only");
            other.Report(255);
            yield return Keys(30);
            bool reacted=false;
            for(int i=0;i<165;i++){
                if(peer && i<72 && i%15==0)sender.Report(218);
                reacted|=beast.State!=MonsterAI.Activity.Idle;
                yield return null;
            }
            Check(reacted,"shared reacts to remote voice");
            Check(peer?reports==0:reports>=3 && last.SourceClientId==other.OwnerClientId && last.Radius<=17 &&
                V.Distance(last.Position,other.transform.position+V.up*1.49f)<.15f,"shared voice reports "+reports+" "+last.Position);
            if(!peer)for(int i=0;i<420 && PlayerRegistry.All.Count>1;i++)yield return null;
            yield break;
        }
        Time.captureFramerate=60;
        var m=beast.transform;
        var centre=new V(60,.46f,0);
        var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position=centre-V.up*.96f;
        ground.transform.localScale=new V(40,1,40);
        m.SetPositionAndRotation(centre,Quaternion.identity);
        Physics.SyncTransforms();
        At(60,9);
        yield return Keys(28);
        Check(reports==0,"microphone off by default");
        float silence=FakeMicrophone.Decibels(new float[1024]);
        var sample=new float[1024];
        Check(beast.Settings.breath.GetData(sample,18000) && FakeMicrophone.Decibels(sample)>-55 && silence<-90,"sample level");
        for(int i=0;i<20;i++)sender.Report(meter.Sample(i==7?-9:-68,i*.05f));
        Check(!meter.Calibrating && meter.Sample(-64,1.1f)==0 && reports==0,"calibration and gate");
        byte whisper=meter.Sample(-49,1.2f);
        byte normal=meter.Sample(-28,1.5f);
        byte shout=meter.Sample(-10,1.8f);
        Check(whisper>0 && whisper<normal && normal<shout && shout==255 && meter.Sample(-10,1.85f)==0,"level mapping "+whisper+" "+normal+" "+shout);
        sender.Report(whisper);
        yield return Keys(40);
        Check(reports==1 && beast.Anger==0 && beast.State==MonsterAI.Activity.Idle,"soft far turns only "+last.Radius);
        sender.Report(normal);
        sender.Report(shout);
        yield return Keys(10);
        float far=beast.Anger;
        Check(reports==2 && last.Kind==NoiseKind.Voice && last.SourceClientId==sender.OwnerClientId && last.Radius<10,"server throttle and owner "+last.Radius);
        yield return Keys(90);
        Check(beast.State==MonsterAI.Activity.Stalk && m.position.z>0,"distant voice approach "+m.position);
        yield return Keys(215);
        Check(beast.State==MonsterAI.Activity.Idle && beast.Anger==0,"voice fades");
        m.SetPositionAndRotation(centre,Quaternion.identity);
        At(60,3);
        yield return Keys(24);
        sender.Report(normal);
        yield return Keys(12);
        float near=beast.Anger;
        Check(near>far && far>0,"same voice far "+far+" near "+near);
        sender.Report(shout);
        yield return Keys(12);
        Check(beast.Anger>near && beast.Anger>=beast.Settings.moveThreshold && last.Radius==17,"shout anger "+beast.Anger);
        yield return Keys(28);
        Check(beast.State!=MonsterAI.Activity.Idle && beast.State!=MonsterAI.Activity.Listen && m.position.z>.1f,"shout pursuit "+beast.State);
        int before=reports;
        t.GetComponent<PlayerHealth>().ServerKill(DeathCause.Monster);
        yield return Keys(15);
        sender.Report(shout);
        Check(!sender.CanReport && reports==before,"no voice when dead");
    }

    IEnumerator Voice(MonsterAI beast,bool peer,bool remote)
    {
        int roars=0;
        LocalSounds.Requested+=(id,p)=>{if(id==SoundId.MonsterRoar)roars++;};
        AudioSource Source(string name)=>FindObjectsByType<AudioSource>(FindObjectsSortMode.None).FirstOrDefault(a=>a.name==name);
        if(remote){
            for(int i=0;i<600 && PlayerRegistry.All.Count<2;i++)yield return null;
            Check(PlayerRegistry.All.Count==2,"network registry");
            if(peer)At(3,.35f);
            yield return Keys(30);
            if(peer)yield return Keys(35,Key.D,Key.LeftShift);
            yield return Keys(110);
            Check(roars==1 && Source("Charge roar") && Source("Charge roar").clip==beast.Settings.chargeRoar,"shared roar "+roars);
            Check(Source("Creature breath") && Source("Creature breath").clip==beast.Settings.breath,"shared airway");
            if(!peer)for(int i=0;i<360 && PlayerRegistry.All.Count>1;i++)yield return null;
            yield break;
        }
        Time.captureFramerate=60;
        var m=beast.transform;
        var centre=new V(60,.46f,0);
        var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position=centre-V.up*.96f;
        ground.transform.localScale=new V(40,1,40);
        m.SetPositionAndRotation(centre,Quaternion.identity);
        Physics.SyncTransforms();
        At(60,-9);
        yield return Keys(42);
        var air=Source("Creature breath");
        Check(air && air.clip && air.clip==beast.Settings.breath && air.spatialBlend==1 && air.isPlaying,"calm airway");
        float calmRate=air.pitch,calmVolume=air.volume;
        void Sound(float radius,V p,NoiseKind kind)=>GameEvents.RaiseNoiseMade(new NoiseInfo{Kind=kind,Position=p,Radius=radius});
        Sound(.001f,centre+V.right*18,NoiseKind.Footstep);
        yield return Keys(55);
        Check(m.position==centre && beast.State==MonsterAI.Activity.Idle,"tiny only turns");
        Sound(6,centre+V.right*18,NoiseKind.Footstep);
        yield return Keys(27);
        Check(m.position==centre && beast.State==MonsterAI.Activity.Listen,"distant listen first");
        yield return Keys(104);
        var move=m.position-centre;
        Check(beast.State==MonsterAI.Activity.Stalk && move.x>.45f && move.magnitude<1.8f,"distant approach "+move+" "+beast.State);
        yield return Keys(145);
        Check(beast.State==MonsterAI.Activity.Idle && V.Distance(m.position,centre)<4,"quiet loses trail "+m.position);
        var origin=m.position;
        Sound(6,origin+V.forward*8,NoiseKind.Footstep);
        yield return Keys(86);
        Check(beast.State==MonsterAI.Activity.Stalk && m.position.z>origin.z+.2f,"within hearing stalk "+beast.State);
        for(int i=0;i<4;i++){Sound(14,origin+V.forward*10,NoiseKind.Mining);yield return Keys(14);}
        yield return Keys(18);
        Check(beast.Anger>.85f && beast.State==MonsterAI.Activity.Crawl,"switch to pursuit "+beast.Anger+" "+beast.State);
        for(int i=0;i<30 && !air.isPlaying;i++)yield return null;
        Check(air.isPlaying && air.volume>calmVolume*2 && air.pitch>calmRate*1.25f,
            "breath gain "+calmVolume+" to "+air.volume+" rate "+calmRate+" to "+air.pitch);
        Check(roars==0,"no roar outside charge");
    }

    IEnumerator Foley(MonsterAI beast)
    {
        Time.captureFramerate=60;
        yield return Keys(30);
        var m=beast.transform;
        var centre=new V(60,.46f,0);
        var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position=centre-V.up*.96f;
        ground.transform.localScale=new V(25,1,25);
        var mat=ground.AddComponent<Footing>();
        m.SetPositionAndRotation(centre-V.forward*1.5f,Quaternion.identity);
        Physics.SyncTransforms();
        At(60,-8);
        yield return Keys(30);
        var pos=m.position;
        void Sound(float radius,V p,NoiseKind kind)=>GameEvents.RaiseNoiseMade(new NoiseInfo{Kind=kind,Position=p,Radius=radius});
        Sound(.001f,pos+V.right*25,NoiseKind.Footstep);
        yield return Keys(33);
        float yaw=V.SignedAngle(V.forward,m.forward,V.up);
        Check(yaw>1 && yaw<10 && beast.Anger==0 && beast.State==MonsterAI.Activity.Idle && m.position==pos,"tiny hint "+yaw);
        Sound(.09f,pos-V.right*.5f,NoiseKind.ItemDrop);
        yield return Keys(33);
        Check(V.SignedAngle(V.forward,m.forward,V.up)<yaw-1 && beast.State==MonsterAI.Activity.Idle,"near faint only");
        LocalSounds.Play(SoundId.OrePickup,pos+V.right);
        yield return Keys(34);
        Check(beast.EarCue.x>0 && beast.EarCue.w<.18f && beast.State==MonsterAI.Activity.Idle,"pickup hint");
        Sound(.72f,pos-V.right*17,NoiseKind.Footstep);
        yield return Keys(30);
        Check(beast.EarCue.x<0 && beast.EarCue.w>0 && beast.EarCue.w<.18f && beast.State==MonsterAI.Activity.Listen,"distant crouch");
        var cfg=beast.Settings;
        var clips=new[]{cfg.clawStone,cfg.clawMetal,cfg.clawWood,cfg.clawDust};
        Check(clips.All(x=>x && x.samples>2000) && cfg.scuttle && cfg.joint,"six imported clips");
        int made=0,mask=0,actual=0,steps=0,joints=0;
        GameEvents.NoiseMade+=n=>made++;
        Sound(14,centre,NoiseKind.Mining);
        for(int i=0;i<610;i++){
            yield return null;
            if(beast.State!=MonsterAI.Activity.Probe)continue;
            var pose=beast.Probe;
            if(pose.weight<.2f)mat.surface=(Footing.MaterialKind)(pose.limb%4);
            if(pose.contact.collider==ground.GetComponent<Collider>())actual|=1<<(int)mat.surface;
            if(i%2!=0)continue;
            foreach(var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)){
                if(a.name!="Claw" || !a.clip || !a.isPlaying || a.spatialBlend<1)continue;
                if(a.clip==cfg.scuttle)steps++;
                if(a.clip==cfg.joint)joints++;
                if(a.clip==clips[(int)mat.surface] && a.volume>.40f && a.time<.14f)mask|=1<<(int)mat.surface;
            }
        }
        Check(actual==15 && mask==15,"material contacts "+actual+" audio "+mask);
        Check(steps>0 && joints>0,"moving voices "+steps+" "+joints);
        Check(made==1 && beast.State==MonsterAI.Activity.Idle,"no self-trigger "+made);
    }

    IEnumerator Circle(MonsterAI beast)
    {
        Time.captureFramerate=60;
        yield return Keys(30);
        var m=beast.transform;
        var centre=new V(60,.46f,0);
        var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position=centre-V.up*.96f;
        ground.transform.localScale=new V(25,1,25);
        var stone=FindFirstObjectByType<HeavyCrystal>().GetComponent<Rigidbody>();
        stone.position=centre+V.up*.17f+V.right*1.95f;
        var deposit=FindFirstObjectByType<OreDeposit>().transform;
        deposit.position=centre-V.up*.46f-V.right*1.95f;
        m.SetPositionAndRotation(centre-V.forward*1.5f,Quaternion.identity);
        Physics.SyncTransforms();
        yield return Keys(35);
        var r=new CrawlRoute();
        foreach(var c in new[]{stone.transform,deposit}){
            var origin=new V(c.position.x,.46f,c.position.z);
            var top=r.SurfacePoint(origin,V.up);
            bool ok=r.Plan(origin-V.forward*2,top,true);
            float peak=0;int nodes=0;
            while(!r.Done){peak=Mathf.Max(peak,r.Current.Point.y);r.Advance();nodes++;}
            Check(ok && peak>top.y-.45f && top.y>.95f,"climb "+c.name+" top "+top+" peak "+peak+" nodes "+nodes);
            Check(r.Plan(top,origin+V.forward*2,true),"exit "+c.name);
        }
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position=centre+V.forward*1.4f+V.up;
        wall.transform.localScale=new V(4,4,.4f);
        Physics.SyncTransforms();
        Check(beast.ClampArm(m.position+V.forward*3.65f).z<1.2f,"wall blocks tip");
        wall.SetActive(false);
        GameEvents.RaiseNoiseMade(new NoiseInfo{Kind=NoiseKind.Mining,Radius=14,Position=centre});
        int frames=0,stuck=0,maxStuck=0;
        float travel=0,angle=0,reach=0,peakRight=0,peakLeft=0;
        var last=m.position;
        int inside=0;
        for(int i=0;i<620;i++){
            yield return null;
            if(beast.State!=MonsterAI.Activity.Probe){if(frames>0)break;continue;}
            frames++;
            float dist=V.Distance(m.position,last);
            travel+=dist;
            angle+=V.SignedAngle(V.ProjectOnPlane(last-centre,V.up),V.ProjectOnPlane(m.position-centre,V.up),V.up);
            if(m.position.x>60)peakRight=Mathf.Max(peakRight,m.position.y);else peakLeft=Mathf.Max(peakLeft,m.position.y);
            if(frames>60 && dist<.003f)stuck++;else stuck=0;
            maxStuck=Mathf.Max(maxStuck,stuck);
            if(Physics.OverlapSphere(m.position,.235f).Any(CrawlRoute.Surface))inside++;
            if(beast.Probe.weight>.9f)reach=Mathf.Max(reach,V.Distance(m.position,m.Find("claw"+beast.Probe.limb).position));
            last=m.position;
        }
        Check(frames>490 && travel>23 && Mathf.Abs(angle)>400,"orbit "+frames+" travel "+travel+" angle "+angle);
        Check(peakRight>.9f && peakLeft>.9f,"over rocks "+peakRight+" "+peakLeft);
        Check(maxStuck<28 && inside==0,"clearance "+inside+" stalled "+maxStuck);
        Check(reach>3.5f,"elongation "+reach);
        Check(beast.State==MonsterAI.Activity.Idle,"search ends");
    }

    IEnumerator Sense(MonsterAI beast)
    {
        Time.captureFramerate=60;
        var m=beast.transform;
        var skull=m.Find("Spine/Skull");
        var ears=Enumerable.Range(0,10).Select(i=>m.Find("Spine/Auricle"+i)).ToArray();
        int Count()=>ears.Count(e=>e.up.y>0);
        void Sound(V point,float range,NoiseKind kind=NoiseKind.Mining)=>GameEvents.RaiseNoiseMade(new NoiseInfo{Position=point,Radius=range,Kind=kind});
        yield return Keys(30);
        Check(ears.All(e=>e.up.y<-.65f),"sleeping ears");
        Sound(m.position+m.right*2.9f,.72f,NoiseKind.Footstep);
        yield return Keys(22);
        int quiet=Count();
        Check(quiet>0 && quiet<=3 && ears[5].up.y>0 && ears[4].up.y<0,"quiet right "+quiet);
        yield return Keys(190);
        Check(Count()==0,"settled");
        Sound(m.position+m.right*2.9f,14);
        yield return Keys(22);
        int loud=Count();
        Check(loud>quiet && ears[5].up.y>0 && ears[4].up.y<0,"loud right "+loud);
        yield return Keys(250);
        Sound(m.position+m.forward*1.1f,.72f,NoiseKind.Footstep);
        yield return Keys(22);
        Check(Count()>quiet && beast.EarCue.w<0,"near response "+Count());
        int mask=0,last=-1,frames=0;
        float min=0,max=0,error=0;
        string order="";
        for(int i=0;i<620;i++){
            if(beast.State==MonsterAI.Activity.Probe){
                var p=beast.Probe;
                frames++;
                if(p.weight>.55f){
                    mask|=1<<p.limb;
                    if(p.limb!=last){last=p.limb;order+=last;}
                    error=Mathf.Max(error,V.Distance(p.tip,m.Find("claw"+p.limb).position));
                }
                float a=V.SignedAngle(m.forward,skull.forward,m.up);
                min=Mathf.Min(a,min);max=Mathf.Max(a,max);
            }else if(frames>0)break;
            yield return null;
        }
        Check(mask==255 && order=="01357642" && frames>480,"sweep "+order+" frames "+frames);
        Check(error<.24f,"claw alignment "+error);
        Check(min<-85 && max>85,"neck "+min+" to "+max);
        yield return Keys(100);
        Check(Count()==0 && beast.State==MonsterAI.Activity.Idle,"relax after probe");
        Sound(m.position+m.forward*1.1f,14);
        yield return Keys(32);
        var rear=m.position-m.forward*1.56f;
        At(rear.x,rear.z);
        int delay=0;
        while(delay<540 && beast.State!=MonsterAI.Activity.Strike){delay++;yield return null;}
        Check(delay>225 && delay<400,"rear contact delay "+delay);
        yield return Keys(32);
        Check(t.GetComponent<PlayerHealth>().Health==66,"rear hit");
    }

    IEnumerator Hunt(MonsterAI beast,bool peer,bool remote)
    {
        var health=t.GetComponent<PlayerHealth>();
        if(remote){
            for(int i=0;i<600 && PlayerRegistry.All.Count<2;i++)yield return null;
            Check(PlayerRegistry.All.Count==2,"network registry");
            if(peer)At(.65f,-2.05f);
            yield return Keys(30);
            if(peer)yield return Keys(34,Key.LeftCtrl,Key.W);
            bool probing=false,attacking=false,earsUp=false;
            for(int i=0;i<240;i++){
                earsUp|=beast.transform.Find("Spine/Auricle0").up.y>0 || beast.transform.Find("Spine/Auricle1").up.y>0;
                probing|=beast.State==MonsterAI.Activity.Probe;
                attacking|=beast.State==MonsterAI.Activity.Strike;
                if(peer)InputSystem.QueueStateEvent(kb,new KeyboardState(Key.LeftCtrl));
                yield return null;
            }
            Check(probing && attacking,"shared touch and strike "+probing+" "+attacking);
            Check(earsUp,"shared ear response");
            Check(FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Any(a=>a.name=="Claw" && a.clip && a.spatialBlend==1),"shared local monster audio");
            Check(peer?health.Health<100:health.Health==100,"right victim "+health.Health);
            if(!peer)for(int i=0;i<600 && PlayerRegistry.All.Count>1;i++)yield return null;
            yield return Keys(35);
            yield break;
        }
        Time.captureFramerate=60;
        Check(health && PlayerRegistry.All.Count==1 && health.Health==100,"registry and hp");
        var start=beast.transform.position;
        void Sound(V point,float range,NoiseKind kind=NoiseKind.Footstep)=>GameEvents.RaiseNoiseMade(new NoiseInfo{Position=point,Radius=range,Kind=kind});
        yield return Keys(50);
        Check(beast.State==MonsterAI.Activity.Idle,"initial quiet");
        Sound(start+V.right*8,6);
        yield return Keys(38);
        Check(beast.State==MonsterAI.Activity.Listen && beast.transform.position==start,"longer hearing");
        yield return Keys(240);
        Check(beast.State==MonsterAI.Activity.Idle && beast.transform.position.x>start.x+.35f,"distant trail ends");
        beast.transform.SetPositionAndRotation(start,Quaternion.Euler(0,180,0));
        At(.65f,-2.05f);yield return Keys(18,Key.LeftCtrl);
        yield return Keys(35,Key.LeftCtrl,Key.W);
        bool felt=false,strike=false;
        int deaths=0;GameEvents.PlayerDied+=d=>deaths++;
        for(int i=0;i<450&&health.IsAlive;i++){
            felt|=beast.State==MonsterAI.Activity.Probe;
            strike|=beast.State==MonsterAI.Activity.Strike;
            yield return Keys(1,Key.LeftCtrl);
        }
        Check(felt && strike,"crouched probe then strike "+felt+" "+strike);
        Check(!health.IsAlive && deaths==1,"server death "+health.Health+" count "+deaths);
        yield return Keys(325);
        Check(health.IsAlive && body.enabled && health.Health==100 && V.Distance(t.position,new V(0,0,-7))<.2f,"test revive "+t.position);
        yield return Keys(310);
        Check(beast.State==MonsterAI.Activity.Idle,"no endless chase "+beast.State+" age "+beast.Age+" pos "+beast.transform.position+" hp "+health.Health);
        beast.transform.SetPositionAndRotation(start,Quaternion.Euler(0,180,0));
        At(3,.35f);
        yield return Keys(12);
        bool braceSeen=false,dashSeen=false;
        int calls=0;
        LocalSounds.Requested+=(id,p)=>{if(id==SoundId.MonsterRoar)calls++;};
        for(int i=0;i<100;i++){
            braceSeen|=beast.State==MonsterAI.Activity.Brace;dashSeen|=beast.State==MonsterAI.Activity.Charge;
            if(i<31)yield return Keys(1,Key.D,Key.LeftShift);else yield return Keys(1);
            if(dashSeen && beast.State==MonsterAI.Activity.Recover)break;
        }
        Check(braceSeen && dashSeen,"charge telegraph and rush "+braceSeen+" "+dashSeen+" "+beast.transform.position);
        Check(health.Health==50,"rush single hit "+health.Health);
        var roar=FindObjectsByType<AudioSource>(FindObjectsSortMode.None).FirstOrDefault(a=>a.name=="Charge roar");
        Check(calls==1 && roar && roar.isPlaying && roar.clip==beast.Settings.chargeRoar && roar.spatialBlend==1,"charge roar once "+calls);
        var stop=beast.transform.position;
        Sound(stop+V.right*4,11);
        int frames=0;
        while(beast.State==MonsterAI.Activity.Recover && frames<80){frames++;yield return null;}
        yield return Keys(24);
        Check(frames<=23 && beast.transform.position.x>stop.x+.15f,"fast recovery and follow "+frames+" frames "+beast.transform.position);
        At(0,-7);yield return Keys(620);
        var wall=FindObjectsByType<AcousticWall>(FindObjectsSortMode.None).First(w=>w.transform.localScale.x<7);
        var center=wall.transform.position;center.y=.46f;
        var front=center+wall.transform.forward*.79f;
        var behind=center-wall.transform.forward*.79f;
        beast.transform.SetPositionAndRotation(front,Quaternion.LookRotation(-wall.transform.forward));
        At(behind.x,behind.z);
        yield return Keys(20);
        int hp=health.Health;
        Sound(front+wall.transform.right*.25f,12,NoiseKind.Mining);
        yield return Keys(145);
        Check(health.Health==hp,"no attacks through wall");
        Check(AcousticWall.Trace(front,front+wall.transform.right*.5f,35,out var echo,out var other)&&echo.gain>.1f&&other.gain>0,"mine echoes "+echo.gain+" "+other.gain);
    }

    IEnumerator Start()
    {
        Application.runInBackground=true;
        QualitySettings.vSyncCount=0;
        Application.targetFrameRate=60;
        #if UNITY_EDITOR
        InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        #endif
        InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        kb=InputSystem.AddDevice<Keyboard>();
        for(int i=0;i<8;i++)yield return null;
        bool peer=Has("-peer"), remote=peer || Has("-listen");
        if(!remote) Shot("overview",FindFirstObjectByType<Camera>());
        var fake=FindFirstObjectByType<FakeNetworkManager>();
        fake.Begin(!peer);
        var nm=NetworkManager.Singleton;
        for(int i=0;i<600 && nm.LocalClient?.PlayerObject==null;i++) yield return null;
        if(nm.LocalClient?.PlayerObject==null){Check(false,"spawn"); Exit();yield break;}
        t=nm.LocalClient.PlayerObject.transform;
        body=t.GetComponent<CharacterController>();
        yield return Keys(15);
        Check(body.enabled && body.isGrounded,"local controller "+t.position);
        Check(Camera.allCamerasCount==1 && t.GetComponentInChildren<Camera>() && FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length==1,"one camera and listener");
        Check(t.GetComponentInChildren<FirstPersonRig>() && !t.Find("Miner").gameObject.activeSelf,"local rig without third person model");
        int hits=0,noise=0,breaks=0,blocks=0;
        Pickaxe.SurfaceHit+=(kind,pos)=>{if(kind==Pickaxe.ContactKind.Break)breaks++; if(kind==Pickaxe.ContactKind.Blocked)blocks++;};
        Check(FindObjectsByType<OreDeposit>(FindObjectsSortMode.None).Count(x=>x.IsSpawned)==3,"3 network deposits");
        MineYourBusiness.Core.LocalSounds.Requested+=(id,pos)=>{if(id==MineYourBusiness.Core.SoundId.PickaxeHit)hits++;};
        MineYourBusiness.Core.GameEvents.NoiseMade+=info=>{if(info.Kind==MineYourBusiness.Core.NoiseKind.Mining)noise++;};
        var pickMouse=InputSystem.AddDevice<Mouse>();
        var beast=FindFirstObjectByType<MonsterAI>();
        Check(beast && beast.IsSpawned && beast.IsServer==!peer,"authority");
        if(!beast){Exit();yield break;}
        bool alerted=false;
        int footsteps=0;
        float loudest=0,heavyDrop=0;
        GameEvents.NoiseMade+=info=>{
            if(info.Kind==NoiseKind.Footstep){footsteps++;loudest=Mathf.Max(loudest,info.Radius);}
            if(info.Kind==NoiseKind.ItemDrop)heavyDrop=Mathf.Max(heavyDrop,info.Radius);
        };
        if(Has("-lure")||Has("-lurenet")){yield return Lure(beast,peer,remote,pickMouse);Exit();yield break;}
        if(Has("-mic")||Has("-micnet")){yield return Mic(beast,peer,remote);Exit();yield break;}
        if(Has("-voice")||Has("-voicenet")){yield return Voice(beast,peer,remote);Exit();yield break;}
        if(Has("-foley")){yield return Foley(beast);Exit();yield break;}
        if(Has("-circle")){yield return Circle(beast);Exit();yield break;}
        if(Has("-sense")){yield return Sense(beast);Exit();yield break;}
        if(Has("-hunt") || Has("-huntnet")){
            yield return Hunt(beast,peer,remote);
            Exit();yield break;
        }
        if(Has("-acoustic")){
            Time.captureFramerate=60;
            var move=t.GetComponent<PlayerMovement>();
            var beastStart=beast.transform.position;
            var panels=FindObjectsByType<AcousticWall>(FindObjectsSortMode.None);
            Check(panels.Length==17,"walls "+panels.Length);
            var wall=panels.First(w=>w.transform.localScale.x<7);
            var a=wall.transform.position+wall.transform.forward*1.6f;
            var b=wall.transform.position-wall.transform.forward*1.6f;
            Check(!AcousticWall.Trace(a,b,24,out _,out _),"wall blocks");
            Check(AcousticWall.Trace(a,a+wall.transform.right*.5f,24,out var echo,out _) &&
                echo.distance>2.6f && echo.gain>.2f,"reflection "+echo.distance+" "+echo.gain);
            yield return Keys(65);
            Check(beast.State==MonsterAI.Activity.Idle,"initial silence");
            At(-.65f,-2.4f);
            yield return Keys(18,Key.LeftCtrl);
            Check(move.Crouching && body.height<1.3f && Camera.main.transform.localPosition.y<1.16f,"low stance");
            loudest=0;
            yield return Keys(92,Key.LeftCtrl,Key.W);
            Check(footsteps>0 && loudest<1 && beast.Anger<.1f,"stealth "+loudest+" "+beast.Anger);
            yield return Keys(15);
            Check(!move.Crouching && body.height>1.8f,"standing");
            At(3,-2);yield return Keys(12);
            yield return Keys(74,Key.W);
            Check(beast.Anger>.46f && V.Distance(beast.transform.position,beastStart)>.06f,"near walking "+beast.Anger+" "+beast.transform.position);
            yield return Keys(65);
            loudest=0;
            yield return Keys(2,Key.Space);yield return Keys(58);
            Check(loudest>7 && beast.Anger>.6f,"landing "+loudest+" "+beast.Anger);
            yield return Keys(25);
            Check(FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(p=>p.name=="Blood bead"),"liquid");
            foreach(var k in new[]{"Stone","Metal","Wood","Dust"}){
                At(k=="Stone"||k=="Wood"?-4:5,k=="Wood"||k=="Dust"?1:-10);
                yield return Keys(18);yield return Keys(42,Key.W);
                var boots=t.GetComponentsInChildren<AudioSource>().Where(c=>c.name=="Boot" && c.clip);
                Check(boots.Any(x=>x.clip.name=="Step"+k),"boot "+k+" "+string.Join(",",boots.Select(x=>x.clip.name)));
            }
            Check(FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Any(p=>p.name=="Wall reflection"&&p.clip),"echo played");
            At(4,-9);yield return Keys(20);
            bool drained=false;
            for(int j=0;j<390;j++){
                yield return Keys(1,Key.LeftShift,(j/85)%2==0?Key.W:Key.S);
                drained|=move.Stamina<.005f;
            }
            Check(drained,"sprint exhausted "+move.Stamina);
            yield return Keys(325);
            Check(move.Stamina>.99f,"recovery");
            Check(beast.State==MonsterAI.Activity.Idle,"calm after resting");
            var oldPos=beast.transform.position;
            At(oldPos.x+1.6f,oldPos.z);
            yield return Keys(15);
            yield return Keys(39,Key.LeftShift,Key.W);
            Check(beast.Anger>=.46f && beast.State!=MonsterAI.Activity.Idle,"near sprint "+beast.Anger);
            Exit();yield break;
        }
        if(Has("-heavy")){
            if(remote)for(int i=0;i<650 && FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Length!=2;i++)yield return null;
            yield return Keys(65);
            var crystal=FindFirstObjectByType<HeavyCrystal>();
            var local=t.GetComponent<PlayerCarry>();
            Check(crystal && crystal.IsSpawned,"heavy spawned");
            if(!crystal){Exit();yield break;}
            int dragging=0;
            MineYourBusiness.Core.GameEvents.NoiseMade+=info=>{if(info.Kind==MineYourBusiness.Core.NoiseKind.CrystalDrag)dragging++;};
            At(remote&&!peer?-4.41f:-3.55f,-6.57f);
            InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(remote&&!peer?322:0,-345));yield return Keys(30);
            Debug.Log("PROBE heavy start "+crystal.transform.position+" grounded "+crystal.GetComponent<OreItem>().CanPickUp);
            if(!remote || peer)yield return Keys(2,Key.E);
            for(int k=0;k<120 && !crystal.GetComponent<OreItem>().IsCarried;k++)yield return null;
            yield return Keys(8);
            Check(local.Dragging==(!remote || peer) && crystal.GetComponent<OreItem>().IsCarried,"first grip");
            if(!remote){
                var dragAudio=crystal.GetComponent<AudioSource>();
                var chips=crystal.GetComponentInChildren<ParticleSystem>();
                Check(!dragAudio.isPlaying && chips.particleCount==0,"silent grip");
                Shot("drag",Camera.main);
                var startPos=t.position;
                float topY=startPos.y;
                for(int i=0;i<65;i++){InputSystem.QueueStateEvent(kb,new KeyboardState(Key.W,Key.Space));yield return null;topY=Mathf.Max(topY,t.position.y);}
                float travel=t.position.z-startPos.z;
                Check(topY-startPos.y<.03f && travel>.79f && travel<1f,"solo walk and no jump "+travel+" y "+topY);
                Check(dragging>0,"drag noise "+dragging);
                Check(dragAudio.isPlaying && dragAudio.volume>.1f && chips.particleCount>0,"scrape and chips "+dragAudio.volume+" "+chips.particleCount);
                yield return Keys(28);
                Check(!dragAudio.isPlaying && chips.particleCount==0,"stopped scrape");
                yield return Keys(2,Key.E);yield return Keys(115);
                var variation=new SoundVariation();
                float lastPitch=0;bool varied=true;
                for(int iteration=0;iteration<32;iteration++){
                    variation.Play(dragAudio,dragAudio.clip,1,.5f);
                    varied &= Mathf.Abs(lastPitch-dragAudio.pitch)>.02f;
                    lastPitch=dragAudio.pitch;dragAudio.Stop();
                }
                Check(varied,"pitch variation");
                Check(!local.Holding && crystal.GetComponent<OreItem>().CanPickUp,"solo release");
                Check(heavyDrop>=10,"heavy thud "+heavyDrop);
            }else{
                yield return Keys(30);
                if(!peer)yield return Keys(2,Key.E);
                for(int k=0;k<90 && !crystal.Paired;k++)yield return null;
                yield return Keys(22);
                Check(crystal.Paired && local.Holding && !local.Dragging,"shared grip");
                if(!peer)InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(-322,0));
                yield return Keys(10);
                var startPos=t.position;
                yield return Keys(26,Key.W);
                var travel=t.position.z-startPos.z;
                Check(travel>1.08f && travel<1.53f && crystal.Paired,"paired walk "+travel);
                Check(!crystal.GetComponent<AudioSource>().isPlaying && crystal.GetComponentInChildren<ParticleSystem>().particleCount==0,"silent pair");
                float teamSpeedStart=t.position.z;
                yield return Keys(12,Key.W);
                Check(Mathf.Abs((t.position.z-teamSpeedStart)*5f-3.15f)<.28f,"paired steady speed "+(t.position.z-teamSpeedStart)*5f);
                yield return Keys(25);
                if(Has("-leaderout")){
                    if(!peer){
                        yield return Keys(125);
                        Check(local.Dragging && !crystal.Paired,"primary disconnect promotes partner");
                        yield return Keys(2,Key.E);yield return Keys(110);
                        Check(!local.Holding && crystal.GetComponent<OreItem>().CanPickUp,"promoted player releases");
                    }
                    Exit();yield break;
                }
                if(peer)yield return Keys(2,Key.E);
                yield return Keys(32);
                Check(!crystal.Paired && local.Dragging==!peer,"primary releases and partner drags");
                if(peer)InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(-322,0));
                yield return Keys(12);
                if(peer)yield return Keys(2,Key.E);
                yield return Keys(32);
                Check(crystal.Paired && local.Holding,"rejoin");
                yield return Keys(12);
                if(!peer){
                    yield return Keys(120);
                    Check(local.Dragging && !crystal.Paired,"disconnect leaves one dragging");
                    yield return Keys(2,Key.E);yield return Keys(110);
                    Check(!local.Holding && crystal.GetComponent<OreItem>().CanPickUp,"last player releases");
                }
            }
            Exit();yield break;
        }
        void Click(bool down)=>InputSystem.QueueStateEvent(pickMouse,new MouseState().WithButton(MouseButton.Left,down));
        if(remote){
            for(int i=0;i<1200 && FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Length!=2;i++)yield return null;
            var other=FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).FirstOrDefault(w=>!w.IsOwner);
            Check(other && !other.GetComponent<CharacterController>().enabled && !other.GetComponentInChildren<Camera>() && other.GetComponentInChildren<Renderer>(),"remote visible, no input or camera");
            Check(other && !other.GetComponentInChildren<FirstPersonRig>(),"no remote first person model");
            if(other){
                yield return Keys(25);
                var p=t.position;
                yield return Keys(65,peer?Key.W:Key.A);
                yield return Keys(90);
                var d=t.position-p;
                Check(peer?d.z>2 && Mathf.Abs(d.x)<.1f:d.x< -2 && Mathf.Abs(d.z)<.1f,"own move "+d);
                Check(peer?other.transform.position.x< -2:other.transform.position.z> -5,"other move "+other.transform.position);
                yield return Keys(45);
                if(peer)At(-2.32f,-3.17f);
                yield return Keys(38);
                bool swung=false;
                float remoteShake=0;
                if(peer)Click(true);
                for(int k=0;k<290;k++){
                    if(hits>=3 && peer && pickMouse.leftButton.isPressed)Click(false);
                    if(beast.State==MonsterAI.Activity.Crawl && beast.Anger>.4f)alerted=true;
                    yield return null;
                    remoteShake=Mathf.Max(remoteShake,Mathf.Abs(Camera.main.transform.localPosition.z-.092f));
                    if(!peer && other && Quaternion.Angle(other.transform.Find("Miner/Shoulder_R").localRotation,Quaternion.Euler(-49,0,0))>45 &&
                       other.transform.Find("Miner/Glove").localPosition.z>.08f)swung=true;
                }
                Check(peer || swung,"remote pick swing");
                Check(alerted,"shared response");
                Check(peer?footsteps==0:footsteps>0,"steps server only "+footsteps);
                Check(peer?remoteShake>.004f:remoteShake<.0001f,"owner-only camera kick "+remoteShake);
                Check(hits==3 && noise==(peer?0:3),"client impact "+hits+" server noise "+noise);
                var drops=FindObjectsByType<OreItem>(FindObjectsSortMode.None).Where(x=>!x.Heavy).ToArray();
                Check(drops.Length==1 && breaks==1 && drops[0].IsSpawned && !drops[0].IsCarried,"network drop "+drops.Length+" breaks "+breaks);
                if(drops.Length>0)Debug.Log("PROBE network pos "+drops[0].transform.position+" ID "+drops[0].NetworkObjectId);
                if(peer){
                    InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,-360));yield return Keys(25);
                    yield return Keys(3,Key.E);
                }
                for(int i=0;i<90&&!drops[0].IsCarried;i++)yield return null;
                yield return Keys(8);
                var holder=peer?t:other.transform;
                var pc=holder.GetComponent<PlayerCarry>();
                if(!peer)drops[0].ServerInteract(nm.LocalClientId);
                Check(pc.Holding && drops[0].IsCarried && drops[0].LastCarrierId==pc.OwnerClientId && FindObjectsByType<PlayerCarry>(FindObjectsSortMode.None).Count(c=>c.Holding)==1,"exclusive client pickup");
                Check(peer?!t.GetComponentInChildren<FirstPersonRig>().transform.Find("Hands/Hand_R/Pickaxe").gameObject.activeSelf:!holder.Find("Miner/Shoulder_R/Pickaxe").gameObject.activeSelf,"carried tool hidden");
                yield return Keys(18);
                soundCount=0;
                if(peer)yield return Keys(2,Key.E);
                bool midair=false;
                double startHover=-1, endHover=-1;
                V frozen=V.zero;
                float drift=0;
                for(int k=0;k<125;k++){
                    yield return null;
                    if(drops[0].IsCarried)continue;
                    V pos=drops[0].transform.position;
                    if(startHover<0){
                        startHover=Time.timeAsDouble;frozen=pos;
                        if(!peer)drops[0].ServerInteract(nm.LocalClientId);
                        Check(!drops[0].CanPickUp && !drops[0].IsCarried,"network pickup locked while hovering");
                    }
                    if(Time.timeAsDouble-startHover<.35)drift=Mathf.Max(drift,V.Distance(frozen,pos));
                    if(pos.y>.38f && pos.y<frozen.y-.065f){
                        midair=true;
                        if(endHover<0)endHover=Time.timeAsDouble;
                    }
                }
                Check(startHover>0 && drift<.04f && endHover-startHover>.47 && endHover-startHover<1.05 && frozen.y<.98f && frozen.y>.72f,"network hover "+(endHover-startHover)+" drift "+drift);
                Check(soundCount>=1,"network impact sound "+soundCount);
                Check(midair && drops[0].CanPickUp,"network pickup unlocks on ground");
                Check(!pc.Holding && !drops[0].IsCarried && drops[0].GetComponent<Collider>().enabled,"client drop "+drops[0].transform.position);
                if(peer){
                    InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,-292));yield return Keys(12);
                    yield return Keys(2,Key.E);yield return Keys(22);Check(pc.Holding,"pickup before disconnect");
                }else{
                    yield return Keys(24);
                    Check(pc && pc.Holding,"held before disconnect");
                    yield return Keys(142);
                    Check(!drops[0].IsCarried && drops[0].GetComponent<Collider>().enabled && !other,"drop on disconnect");
                }
            }
            Exit();yield break;
        }
        Application.targetFrameRate=-1;
        Time.captureFramerate=60;
        Shot("start",Camera.main);
        var hand=t.GetComponentInChildren<FirstPersonRig>().transform.Find("Hands/Hand_R");
        Check(hand.Find("Pickaxe"),"held tool");
        float missShake=0;
        var source=fake.GetComponentInChildren<AudioSource>();
        var clip=(AudioClip)typeof(FakeNetworkManager).GetField("pickaxeHit",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(fake);
        Check(clip && clip.length>.5f && source,"impact audio attached");
        Click(true);yield return Keys(2);Click(false);
        for(int k=0;k<70;k++){
            yield return null;
            missShake=Mathf.Max(missShake,Mathf.Abs(Camera.main.transform.localPosition.z-.092f));
        }
        Check(missShake<.0001f && !source.isPlaying,"silent miss, no kick");
        Check(hits==0 && noise==0,"miss");
        At(6.6f,-7.84f);yield return Keys(20);
        Shot("ore",Camera.main);
        bool movie=Has("-movie");
        if(movie && Has("-old")){
            Directory.CreateDirectory("PickFrames");
            for(int f=0;f<18;f++){yield return null;Shot("PickFrames/p"+f.ToString("D3"),Camera.main);}
        }
        var idle=hand.localRotation;
        yield return Keys(2,Key.Escape);yield return Keys(2);
        Click(true);yield return Keys(72);Click(false);yield return Keys(5);
        Check(hits==0 && noise==0,"recapture without hit");
        Click(true);
        float shake=0;
        bool audible=false;
        for(int i=0;i<78;i++){
            yield return null;
            if(source && source.isPlaying)audible=true;
            if(hits>0 && i<34)Debug.Log("PROBE hit frame "+(i+18));
            shake=Mathf.Max(shake,Mathf.Abs(Camera.main.transform.localPosition.z-.092f));
            if(movie && Has("-old"))frame="PickFrames/p"+(i+18).ToString("D3");
            if(i==2 || i==10)Click(false);
            if(i==8)Click(true);
            if(i==10)pose="grasp";
            if(i==29)pose="swing";
            if(i==21){pose="windup";Check(Quaternion.Angle(hand.localRotation,idle)>22,"raise");}
            if(i==34){
                pose="strike";measure=true;
            }
            if(i==39)pose="chips";
        }
        Check(shake>.008f && shake<.015f && Mathf.Abs(Camera.main.transform.localPosition.z-.092f)<.0001f,"kick and reset "+shake);
        Check(audible,"audible source playing at "+AudioSettings.outputSampleRate);
        Check(hits==1 && noise==1,"one contact "+hits+" noise "+noise);
        Check(Quaternion.Angle(hand.localRotation,idle)<1,"recover");
        Check(!FindObjectsByType<OreItem>(FindObjectsSortMode.None).Any(x=>!x.Heavy),"one strike no ore");
        At(-2.32f,-3.17f);yield return Keys(20);
        var guideHand=hand.parent.Find("Hand_L");
        var shaft=hand.Find("Pickaxe");
        Click(true);
        float maxOffset=0, wristChange=0;
        var lastR=hand.localRotation;
        int n=hits;
        for(int f=0;f<272;f++){
            yield return null;
            if(f==143)Click(false);
            if(f==155)Check(breaks==0 && !FindObjectsByType<OreItem>(FindObjectsSortMode.None).Any(x=>!x.Heavy),"two hits still solid");
            if(f==166)pose="burst";
            if(f>=171 && f<191)InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,-18));
            if(f==255)pose="dropped";
            if(f==62)pose="between";
            if(f==22)pose="top";
            if(f==34)pose="contact";
            if(f>14 && f<170){
                var palm=guideHand.TransformPoint(new V(0,-.012f,.056f));
                var rel=shaft.InverseTransformPoint(palm);
                maxOffset=Mathf.Max(maxOffset,new Vector2(rel.x,rel.z).magnitude);
                wristChange=Mathf.Max(wristChange,Quaternion.Angle(lastR,hand.localRotation));
            }
            lastR=hand.localRotation;
            if(hits>n){Debug.Log("PROBE continuous frame "+f);n=hits;}
            if(movie && Has("-old"))frame="PickFrames/p"+f.ToString("D3");
        }
        var ore=FindObjectsByType<OreItem>(FindObjectsSortMode.None).Where(x=>!x.Heavy).ToArray();
        Check(breaks==1 && ore.Length==1 && ore[0].IsSpawned && !ore[0].IsCarried && ore[0].transform.position.y<.45f && ore[0].transform.position.y>.05f,"one drop on floor "+ore.Length+" "+(ore.Length>0?ore[0].transform.position:V.zero));
        Check(FindObjectsByType<OreDeposit>(FindObjectsSortMode.None).Count(x=>x.Depleted)==1,"one exhausted deposit");
        var grip=t.GetComponent<PlayerCarry>();
        var rockBody=ore[0].GetComponent<Rigidbody>();
        int landingNoise=0;
        V landingPoint=V.zero;
        MineYourBusiness.Core.GameEvents.NoiseMade+=info=>{if(info.Kind==MineYourBusiness.Core.NoiseKind.ItemDrop){landingNoise++;landingPoint=info.Position;}};
        if(movie)Directory.CreateDirectory("CarryFrames");
        double freed=0,fallTime=0;
        V anchor=V.zero;
        float maxDrift=0;
        for(int i=0;i<298;i++){
            if(i>=42 && i<62)InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,18));
            if(i>=169 && i<209)InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,-19.5f));
            if(i>=116 && i<134)InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,15));
            InputSystem.QueueStateEvent(kb,new KeyboardState(i==18 || i==154 ? Key.E : i>=74 && i<96 ? Key.D : Key.None));
            if(i==63)Click(true);
            if(i==110)Click(false);
            yield return null;
            if(i==38)Check(grip.Holding && !shaft.gameObject.activeSelf && !ore[0].GetComponent<Collider>().enabled,"pickup hides pickaxe");
            if(i==70){pose="held";soundCount=0;heard=false;gritHeard=false;mostChips=0;maxSound=0;}
            if(i==154){
                freed=Time.timeAsDouble;
                anchor=rockBody.position;
                Check(!grip.Holding && !ore[0].IsCarried && rockBody.isKinematic && anchor.y>1.75f && V.Distance(Camera.main.transform.TransformPoint(grip.ViewGrip),rockBody.position)<.01f && landingNoise==0,"released from hands "+rockBody.position+" vs "+Camera.main.transform.TransformPoint(grip.ViewGrip));
            }
            if(i>154 && i<184)maxDrift=Mathf.Max(maxDrift,V.Distance(rockBody.position,anchor));
            if(i==183)Check(soundCount==0 && maxDrift<.001f && shaft.gameObject.activeSelf && !grip.Holding && landingNoise==0 && rockBody.isKinematic,"hover hands free + pickaxe drift "+maxDrift);
            if(i>154 && !rockBody.isKinematic && fallTime==0)fallTime=Time.timeAsDouble-freed;
            if(i==196){
                Check(fallTime>=.499 && fallTime<.55,"hover duration "+fallTime);
                Check(rockBody.linearVelocity.y< -1.3f && rockBody.position.y>.55f && landingNoise==0,"free fall "+rockBody.position+" v="+rockBody.linearVelocity);
            }
            if(i==122)Check(grip.Holding && !shaft.gameObject.activeSelf && hits==4,"carry while walking no swings");
            if(movie){
                yield return new WaitForEndOfFrame();
                if(i==90){
                    var mesh=ore[0].GetComponentInChildren<MeshRenderer>();
                    Debug.Log("PROBE XY "+Camera.main.WorldToViewportPoint(mesh.transform.position)+" "+Camera.main.WorldToViewportPoint(mesh.bounds.center));
                }
                Shot("CarryFrames/p"+i.ToString("D3"),Camera.main);
            }
        }
        Check(!grip.Holding && shaft.gameObject.activeSelf && ore[0].GetComponent<Collider>().enabled && ore[0].transform.position.y<.45f,"drop and tool back "+ore[0].transform.position);
        Check(heard && soundCount>=1 && firstSound>.4f && firstChips>0,"audible landing "+soundCount+" volume "+firstSound+" chips "+firstChips);
        Check(landingNoise==soundCount && Mathf.Abs(landingPoint.y)<.10f,"matched landing noise "+landingNoise+" at "+landingPoint);
        Check(gritHeard,"falling chips audible");
        yield return Keys(2,Key.E);yield return Keys(10);
        Check(grip.Holding,"pickup again");
        if(!grip.Holding)ore[0].ServerInteract(nm.LocalClientId);
        var highRelease=anchor.y;
        InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,510));yield return Keys(20);
        yield return Keys(1,Key.E);
        var flatRelease=rockBody.position.y;
        Check(!grip.Holding && flatRelease>1.24f && flatRelease<1.42f && highRelease>flatRelease+.4f,"level release "+rockBody.position);
        yield return Keys(10);ore[0].ServerInteract(nm.LocalClientId);
        Check(!grip.Holding && !ore[0].CanPickUp,"server blocks hover pickup");
        yield return Keys(31);ore[0].ServerInteract(nm.LocalClientId);
        Check(!grip.Holding && !ore[0].CanPickUp && rockBody.linearVelocity.y<0,"server blocks falling pickup");
        yield return Keys(90);ore[0].ServerInteract(nm.LocalClientId);
        InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,-432));yield return Keys(20);
        yield return Keys(1,Key.E);
        Check(!grip.Holding && rockBody.position.y<.92f && rockBody.position.y>.65f && V.Distance(Camera.main.transform.TransformPoint(grip.ViewGrip),rockBody.position)<.01f,"down release "+rockBody.position);
        yield return Keys(115);ore[0].ServerInteract(nm.LocalClientId);
        At(-5,-3.14f);yield return Keys(16);yield return Keys(1,Key.E);
        Check(!grip.Holding && rockBody.position.y>.9f && rockBody.position.z< -3.04f,"drop against wall "+rockBody.position);
        yield return Keys(124);
        Check(rockBody.position.y<.34f && rockBody.position.y>.1f && rockBody.position.z< -2.95f,"wall blocks ore "+rockBody.position);
        At(-2.32f,-6f);yield return Keys(12);
        ore[0].ServerInteract(nm.LocalClientId);
        At(0,-7);yield return Keys(12);
        float loadedY=t.position.y,loadedPeak=0;
        yield return Keys(1,Key.Space);
        for(int k=0;k<50;k++){yield return null;loadedPeak=Mathf.Max(loadedPeak,t.position.y-loadedY);}
        Check(grip.Holding && loadedPeak>.69f && loadedPeak<.81f,"loaded jump "+loadedPeak);
        yield return Keys(22,Key.W);float loadedStart=t.position.z;
        yield return Keys(20,Key.W);float loadedWalk=(t.position.z-loadedStart)*3;
        Check(Mathf.Abs(loadedWalk-3.15f)<.1f,"loaded walk "+loadedWalk);
        yield return Keys(20,Key.W,Key.LeftShift);loadedStart=t.position.z;
        yield return Keys(20,Key.W,Key.LeftShift);float loadedRun=(t.position.z-loadedStart)*3;
        Check(Mathf.Abs(loadedRun-5.25f)<.1f,"loaded sprint "+loadedRun);
        yield return Keys(20);At(-2.32f,-6f);yield return Keys(12);
        yield return Keys(23,Key.W,Key.LeftShift);
        yield return Keys(4,Key.W,Key.LeftShift,Key.Space);
        yield return Keys(1,Key.W,Key.LeftShift,Key.E);
        anchor=rockBody.position;
        Check(!grip.Holding && !body.isGrounded && rockBody.isKinematic,"jump release "+anchor);
        yield return Keys(23,Key.W,Key.LeftShift);
        Check(V.Distance(anchor,rockBody.position)<.001f && V.Distance(anchor,grip.WorldGrip)>1.9f && V.Distance(anchor,ore[0].GetComponentInChildren<MeshRenderer>().transform.position)<.001f,"hover stays behind moving player "+rockBody.position);
        yield return Keys(23);
        Check(rockBody.position.y<anchor.y-.15f && Mathf.Abs(rockBody.position.z-anchor.z)<.01f,"drop vertically from rest "+rockBody.position);
        yield return Keys(65);
        Check(rockBody.position.y<.45f,"jump drop landed "+rockBody.position);
        At(-1,-5,6);ore[0].ServerInteract(nm.LocalClientId);yield return Keys(3);yield return Keys(1,Key.E);
        Check(!grip.Holding && rockBody.position.y>6.45f,"drop without nearby floor "+rockBody.position);
        yield return Keys(170);
        Check(maxSound>firstSound && mostChips>firstChips,"high impact louder "+maxSound+" vs "+firstSound+" chips "+mostChips+" vs "+firstChips);
        Check(rockBody.position.y<.45f && rockBody.position.y>.08f,"high drop landed "+rockBody.position);
        At(-2.32f,-3.17f);yield return Keys(20);
        InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,0));yield return Keys(12);
        ore[0].ServerInteract(nm.LocalClientId);yield return Keys(15);
        yield return Keys(1,Key.E);yield return Keys(15);
        Check(!grip.Holding && rockBody.isKinematic,"released before recatch");
        yield return Keys(1,Key.E);yield return Keys(3);
        Check(!grip.Holding && !ore[0].CanPickUp && rockBody.isKinematic,"E cannot recatch in air");
        yield return Keys(111);
        Check(!grip.Holding && ore[0].CanPickUp,"pickup available after landing");
        ore[0].ServerInteract(nm.LocalClientId);yield return Keys(15);
        Check(grip.Holding,"can lift after landing");
        yield return Keys(1,Key.E);yield return Keys(10);
        ore[0].ServerTeleport(new V(-2.32f,.25f,-1.47f));
        Check(!rockBody.isKinematic && !grip.Holding,"teleport cancels hover");
        yield return Keys(55);
        int before=soundCount;
        rockBody.linearVelocity=V.up*3f;
        yield return Keys(12);
        Check(!ore[0].CanPickUp,"pickup locked after bounce");
        yield return Keys(83);
        Check(soundCount>before,"repeat impact without pickup "+soundCount);
        before=soundCount;yield return Keys(40);Check(before==soundCount,"quiet at rest");
        At(-2.32f,-3.17f);yield return Keys(20);
        InputSystem.QueueDeltaStateEvent(pickMouse.delta,new Vector2(0,432));yield return Keys(14);
        Check(hits==4 && noise==4,"hold for 3 strikes then release "+hits+" "+noise);
        Check(maxOffset<.002f,"steady second grip "+maxOffset+" max turn "+wristChange);
        Check(Quaternion.Angle(hand.localRotation,idle)<1,"release returns idle");
        Click(true);yield return Keys(9);yield return Keys(2,Key.Escape);yield return Keys(76);Click(false);yield return Keys(3);
        Check(hits==4,"escape cancels hold");
        Click(true);yield return Keys(4);Click(false);yield return Keys(4);
        At(-5,-4.55f);yield return Keys(20);
        Click(true);bool playedBlock=false;float wallKick=0;
        for(int w=0;w<83;w++){
            yield return null;
            if(w==3)Click(false);
            if(movie && Has("-old"))frame="PickFrames/p"+(272+w).ToString("D3");
            if(w==38)pose="blocked";
            if(source.isPlaying)playedBlock=true;
            wallKick=Mathf.Max(wallKick,Mathf.Abs(Camera.main.transform.localPosition.z-.092f));
        }
        Check(playedBlock && blocks==1 && hits==4 && breaks==1 && wallKick<.0001f,"blocked surface thunk "+blocks+" normal impacts "+hits);
        At(0,-7);yield return Keys(20);
        var eyes=Camera.main.transform;
        var origin=eyes.localPosition;
        var vol=eyes.GetComponentInChildren<UnityEngine.Rendering.Volume>();
        vol.profile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var blur);
        Check(blur && blur.intensity.value==0,"sharp at rest");
        var testMouse=InputSystem.AddDevice<Mouse>();
        InputSystem.QueueDeltaStateEvent(testMouse.delta,new Vector2(0,-900));
        yield return Keys(1);
        if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null){
            Check(Shader.Find("Hidden/Universal Render Pipeline/CameraMotionBlur")!=null,"blur shader");
            Shot("turn",Camera.main);
        }
        Check(Mathf.Abs(blur.intensity.value-.17f)<.001f,"blur on fast turn "+blur.intensity.value);
        yield return Keys(29);
        Check(blur.intensity.value==0,"blur clears");
        Shot("body",Camera.main);
        var rig=t.GetComponentInChildren<FirstPersonRig>().transform;
        var glove=rig.Find("Hands/Hand_L");
        var knee=rig.Find("Hip_R/Knee_R");
        var rest=glove.localPosition;
        Check(Vector3.Angle(Camera.main.transform.forward, Vector3.down)<10,"view down");
        InputSystem.QueueDeltaStateEvent(testMouse.delta,new Vector2(0,739.13f));
        yield return Keys(30);
        var p0=t.position;
        yield return Keys(60,Key.W);
        var pm=t.GetComponent<PlayerMovement>();
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        Debug.Log("PROBE Input: "+kb.wKey.isPressed+" "+((InputAction)typeof(PlayerMovement).GetField("move",flags).GetValue(pm)).ReadValue<Vector2>()+" lock "+typeof(PlayerLook).GetField("controlling",flags).GetValue(t.GetComponent<PlayerLook>())+" focus="+Application.isFocused);
        Check(V.Distance(origin,eyes.localPosition)>.001f && V.Distance(origin,eyes.localPosition)<.015f,"walk camera "+(eyes.localPosition-origin).magnitude);
        float walk=t.position.z-p0.z;
        Check(walk>3.65f && walk<4.4f,"walk "+walk);
        yield return Keys(16);
        Check(t.position.z-p0.z-walk<.38f,"braking "+(t.position.z-p0.z-walk));
        At(0,-7);yield return Keys(12);
        yield return Keys(60,Key.W,Key.LeftShift);
        Check(t.position.z>-.98f && t.position.z<.3f,"sprint "+(t.position.z+7));
        yield return Keys(18);At(0,-7);yield return Keys(12);
        yield return Keys(60,Key.A,Key.W);
        Check(Mathf.Abs(V.Distance(t.position,p0)-walk)<.24f,"diagonal "+V.Distance(t.position,p0));
        yield return Keys(18);At(-5,-7);yield return Keys(12);
        yield return Keys(90,Key.W,Key.LeftShift);
        Shot("wall",Camera.main);
        Check(t.position.z< -3 && t.position.z> -3.25f,"wall "+t.position);
        yield return Keys(18);At(0,-7);yield return Keys(12);
        rest=glove.localPosition;
        float h=0,low=0,high=0,handTravel=0;
        for(int i=0;i<67;i++){InputSystem.QueueStateEvent(kb,new KeyboardState(Key.Space));yield return null;h=Mathf.Max(h,t.position.y);
            handTravel=Mathf.Max(handTravel,V.Distance(rest,glove.localPosition));
            float offset=eyes.localPosition.y-origin.y;
            if(body.isGrounded)low=Mathf.Min(low,offset);else high=Mathf.Max(high,offset);
            if(i==18){
                Shot("jump",Camera.main);
                Check(Quaternion.Angle(knee.localRotation,Quaternion.identity)>25f,"knee at apex "+knee.localEulerAngles+" glove offset "+V.Distance(rest,glove.localPosition));
            }}
        Check(low<-.01f && low>-.045f && high>.006f && Mathf.Abs(eyes.localPosition.y-origin.y)<.001f,"fall, landing, rest "+high+" "+low);
        Check(handTravel>.01f,"glove travel during jump "+handTravel);
        Check(h>1.08f && h<1.23f,"jump apex "+h);
        Check(body.isGrounded && t.position.y<.1f,"landing, no auto repeat");
        foreach(float x in new[]{-5f,0f}){
            yield return Keys(20);At(x,0);yield return Keys(12);
            yield return Keys(92,Key.W);
            Check(t.position.z>5.5f && Mathf.Abs(t.position.y-1.44f)<.1f,"ascent x="+x+" "+t.position);
            yield return Keys(65,Key.S,Key.LeftShift);
            yield return Keys(28);
            Check(t.position.z<1.4f && t.position.y<.1f && body.isGrounded,"descent x="+x+" "+t.position);
        }
        At(4,-5);yield return Keys(15);
        yield return Keys(40,Key.W);
        Check(t.position.z< -3f,"step too high "+t.position);
        yield return Keys(2,Key.W,Key.Space); yield return Keys(29,Key.W);
        Check(t.position.z> -2.25f && t.position.y>.6f,"jump onto box "+t.position);
        yield return Keys(50);At(5,1);yield return Keys(15);
        yield return Keys(60,Key.W);
        Check(t.position.z<3.6f,"rock "+t.position);
        yield return Keys(25);
        var mouse=InputSystem.AddDevice<Mouse>();
        InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(3,0));
        yield return null;
        Check(blur.intensity.value==0,"sharp on slow turn");
        InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(16,0));
        yield return null;
        Check(blur.intensity.value>.06f && blur.intensity.value<.08f,"moderate turn "+blur.intensity.value);
        InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(90,45));
        yield return null; yield return null;
        Check(t.forward.x>.1f && Camera.main.transform.forward.y>.03f,"look "+Camera.main.transform.forward);
        Exit();
    }
}
#endif
