// Extend only into solid texels. Open texels always use their own transmission.
// Three quarters of a 0.8 m tile measured from the first exposed face.
bool ExposedFace(int2 p,int2 stepDir,out int2 q)
{
    q=p;
    int depth=(int)ceil(.6*_PPU);
    [loop] for(int i=1;i<=depth;i++)
    {
        q+=stepDir;
        if(!Inside(q))return false;
        if(_Scene[q]<.99)return true;
    }
    return false;
}

float3 SolidReceiver(int2 p,float2 toward,bool exact,bool sight)
{
    int2 stepDir=int2(sign(toward-WorldOf(p)));
    int2 q;
    float3 light=0;
    if(stepDir.x!=0 && ExposedFace(p,int2(stepDir.x,0),q))
        light=AtReceiver(WorldOf(q),exact,sight);
    if(stepDir.y!=0 && ExposedFace(p,int2(0,stepDir.y),q))
        light=max(light,AtReceiver(WorldOf(q),exact,sight));
    // At an inside corner both axis probes can stay in the adjoining wall.
    if(all(stepDir!=0) && !any(light>0) && ExposedFace(p,stepDir,q))
        light=AtReceiver(WorldOf(q),exact,sight);
    return light;
}
