using System;
using System.Collections.Generic;
using Triforge.Api;

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    // Distant actors use the engine's sprite pictures, never VRAM from
    // another map. Cache the facing lists and shade only opaque pixels.
    private readonly Dictionary<(int Look,int Facing),List<SpriteFrame>> _poses=new();
    private readonly Dictionary<(SpriteFrame Frame,int Shade),SpriteFrame> _shaded=new();

    private void ClearBorderPictures()
    {
        _poses.Clear();
        _shaded.Clear();
    }

    private void DrawBorderActor(BorderActor actor,int x,int y)
    {
        var p=actor.Pose;
        if(p.Hidden || p.Look is <0 or >0xf2)return;
        if(actor.Page is {Trigger: EventTrigger.Action,GameBehavior:false} &&
            GameScripts.Instance.ResidentArt?.Invoke(ResidentSource(actor.Site),x,y,p.Facing,p.Z)==true)return;
        var key=(p.Look,p.Facing);
        if(!_poses.TryGetValue(key,out var frames))
        {
            try { frames=Game.Sprites[(SpriteId)p.Look].Pictures.Walking((Facing)p.Facing); }
            catch(Exception ex)
            {
                Game.Log.Write("Borders",$"No walking picture for {p.Look}: {ex.Message}");
                frames=[];
            }
            _poses[key]=frames;
        }
        if(frames.Count==0)return;
        var frame=EventActorType.Pose(p,frames);
        if(actor.Visit is {} visit)
        {
            var traits=visit.Rule.Traits;
            int shade=traits==null?visit.Rule.Rank:5+(int)traits.Tint;
            if(shade!=0)frame=Tint(frame,shade,traits);
        }
        EventActorType.DrawPose(p,frame,x,y);
    }

    private SpriteFrame Tint(SpriteFrame source,int shade,EncounterTraits traits)
    {
        if(_shaded.TryGetValue((source,shade),out var cached))return cached;
        var image=new ModImage(source.Width,source.Height,new uint[source.Width*source.Height]);
        var data=source.Image.Pixels.Pixels;
        for(int i=0;i<data.Length;i++)
            if((data[i]&0x8000)!=0)
                image.Pixels.Pixels[i]=(ushort)(0x8000|FieldEncounters.ShadePixel(data[i],shade,traits));
        return _shaded[(source,shade)]=new SpriteFrame(image,source.OriginX,source.OriginY){Mirrored=source.Mirrored};
    }
}
