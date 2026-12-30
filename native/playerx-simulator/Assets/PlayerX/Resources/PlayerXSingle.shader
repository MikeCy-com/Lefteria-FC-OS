Shader "PlayerX/Single"
{
    Properties
    {
        _FieldTex ("Grass fibres", 2D) = "gray" {}
        _Print ("Number and chest print", 2D) = "black" {}
        _Skin ("Skin", 2D) = "white" {}
        _Hair ("Hair", 2D) = "white" {}
        _Faces ("PlayerX face atlas", 2D) = "white" {}
        _Features ("Eyes and mouth in atlas", Vector) = (224,169,68,152)
        _Finish ("Skin and hair tone", Vector) = (1,1,0,0)
        _Blink ("Lid closure", Range(0,1)) = 0
        _HairColour ("Locks",Color) = (.12,.11,.09,1)
        _Expression ("Breath, focus, smile", Vector) = (0,0,0,0)
        _HeadShade ("Head centre and radius", Vector) = (0,0,0,0)
        _Drape ("Cross, drag, ripple", Vector) = (0,0,0,0)
        _Jersey ("Jersey", Color) = (1,0.855,0.157,1)
        _Trim ("Trim", Color) = (0.078,0.098,0.137,1)
        _Boot ("Boots", Color) = (0.431,0.898,0.98,1)
        _Keeper ("Goalkeeper", Float) = 0
        _MaterialLevel ("Material budget", Float) = 3
        _LeftArmShade ("Left elbow and radius", Vector) = (0,0,0,0)
        _RightArmShade ("Right elbow and radius", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        // Reuse the complete athlete surface. The pitch draws inexpensive
        // articulated shadows without resubmitting each skinned mesh.
        UsePass "PlayerX/Athlete/SURFACE"
    }
}
