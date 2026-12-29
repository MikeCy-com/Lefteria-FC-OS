using UnityEngine;

namespace PlayerX.Practice
{
    // Static meshes, with the near stand separate so it never blocks the
    // broadcast camera. No individual seat, rail or window GameObjects.
    internal static class Venue
    {
        private const int Steel = 0xa2adb1, Dark = 0x18272f, White = 0xeff2ee, Accent = Ground.Lime;
        private static readonly Vector3 Up = Vector3.up;

        public static void Perimeter(Geometry g)
        {
            Vector3 centre = new Vector3(16, 0, -10.5f);
            Vector3 top = centre + Up * 53;
            for (int i = 0; i < 4; i++)
            {
                Vector3 n = i == 0 ? Vector3.forward : i == 1 ? Vector3.right : i == 2 ? Vector3.back : Vector3.left;
                Vector3 r = Vector3.Cross(n, Up);
                Vector3 a = centre - n * 53 - r * 53 - Up, b = a + r * 106;
                g.Quad(a,b,b+Up*54,a+Up*54, White,1,Geometry.Sky);
                g.Quad(a+Up*54,b+Up*54,top,top, White,1,Geometry.Sky);
                // Layered ridges behind the open corners of the training ground.
                for (int layer = 0; layer < 2; layer++)
                {
                    Vector3 origin = centre - n * (49 - layer * 6) - r * 50;
                    float Ridge(int k) => (layer == 0 ? 8 : 5) + 1.65f * Mathf.Sin(k * .13f + i)
                        + .8f * Mathf.Sin(k * .39f + layer) + .42f * Mathf.Sin(k * 2.73f);
                    for (int k = 0; k < 100; k++)
                    {
                        Vector3 p = origin + r * k;
                        g.Quad(p, p + r, p + r + Up * Ridge(k + 1), p + Up * Ridge(k),
                               layer == 0 ? 0x82999c : 0x486658);
                    }
                }
            }

            for (int s = -1; s <= 1; s += 2)
            {
                float z = s > 0 ? 2.4f : -23.4f;
                g.Tile(-5, z, 42, s * 12, -.014f, 0x5b686e);
                g.Box(-4.3f, 0, z, 40.6f, .84f, s * .16f, Dark);
                g.Box(-4.3f,.84f,z,40.6f,.027f,s*.16f,Steel);
                for (int i = 0; i < 7; i++)
                    Board(g, new Vector3(-1.4f + 5.8f * i, .425f, z - s * .013f), Vector3.back * s, i);
                EndBuilding(g, s);
                for (int end = 0; end < 2; end++)
                    Lights(g, new Vector3(end == 0 ? -3.2f : 35.2f, 0, z + s * 1.85f), s);
            }
        }

        private static void Lights(Geometry g, Vector3 root, int s)
        {
            Vector3 p = root + Up * 11.6f;
            g.Tube(root, p, .079f, Steel);
            g.Tube(root, root + Up * 1.65f, .12f, Dark);
            g.Box(p.x-1.11f, p.y, p.z, 2.22f, 1.04f, .18f * s, Dark);
            for (int i = 0; i < 6; i++)
            for (int j = 0; j < 3; j++)
            {
                Vector3 a = p + Vector3.right * (-1.068f + .36f * i) + Up * (.05f + .32f * j) - Vector3.forward * (.012f * s);
                Vector3 b = a + Vector3.right * .313f;
                g.Quad(a,b,b+Up*.261f,a+Up*.261f,0xfff8dd,1,Geometry.Lamp);
            }
        }

        private static void EndBuilding(Geometry g, int s)
        {
            float x = s > 0 ? 35.8f : -3.8f;
            g.Box(x,0,-23.6f,s*.18f,.85f,26.2f,Dark);
            for (int i = 0; i < 5; i++)
            {
                if (i == 2) continue; // Keep a dark backdrop behind the ball.
                Board(g, new Vector3(x-s*.015f,.425f,-20.9f+5.2f*i),Vector3.left*s,i+1);
            }
            // Recessed ribbon windows and vertical fins along the pavilion.
            float rear = x + s * 2.9f;
            g.Box(rear,0,-25,s*3.5f,4.62f,29,0x26373e);
            for (int i = 0; i < 20; i++)
            {
                float z = -24.96f + i * 1.45f;
                if (i == 0 || i == 19 || i == 5 || i == 14)
                {
                    g.Box(rear-s*.4f,0,z,s*.47f,4.69f,1.42f,0x839297);
                    continue;
                }
                for (int j = 0; j < 2; j++)
                {
                    Vector3 a = new Vector3(rear-s*.023f, .31f + 2.17f*j, z);
                    Vector3 b = a + Vector3.forward * 1.41f;
                    g.Quad(a,b,b+Up*1.98f,a+Up*1.98f,White,.69f+.14f*((i*7+j)%3),Geometry.Glass);
                }
                g.Box(rear-s*.105f,0,z,s*.11f,4.58f,.071f,0x263640);
                g.Box(rear-s*.145f,3.98f,z,s*.08f,.037f,1.38f,Steel);
            }
            g.Box(rear-s*.65f,2.25f,-25,s*.73f,.23f,29,0x293d49);
            g.Box(rear-s*1.4f,4.53f,-25,s*5.2f,.37f,29,0x384955);
            g.Box(rear-s*1.42f,4.85f,-25,s*5.2f,.09f,29,Steel);
            for (int i=0; i<=12; i++)
                g.Box(rear-s*1.12f,0,-24.94f+i*2.39f,s*.12f,4.54f,.115f,Steel);
        }

        public static void Stand(Geometry g, int s)
        {
            float start = s > 0 ? 3.4f : -24.4f;
            for (int row = 0; row < 8; row++)
            {
                float z = start + s * row * .86f, y = .4f + row * .46f;
                g.Box(-5.4f,0,z,42.84f,y,.86f*s,0x5c6a73);
                g.Box(-5.4f,y-.07f,z-.015f*s,42.84f,.07f,.04f*s,0x89969b);
                for (int col = 0; col < 68; col++)
                {
                    float x = -5.31f + col * .63f;
                    if (col%14 < 2)
                    {
                        g.Box(x,y-.23f,z-s*.42f,.63f,.231f,.42f*s,0x758289);
                        if (col%14 == 0)
                            g.Box(x,y-.26f,z-s*.43f,1.24f,.025f,.033f*s,0xc3bb79);
                        continue;
                    }
                    int tone = (col / 14 + row / 4) % 2 == 0 ? 0x224150 : 0x172b37;
                    if ((col + row * 2) % 17 < 2) tone = 0x76a633;
                    if (row == 0) tone = 0x395261;
                    float light = .97f - row * .04f + .022f * ((col*7+row)%3);
                    Vector3 a = new Vector3(x,y+.24f,z+s*.16f), w = Vector3.right*.52f;
                    Vector3 b = a+Vector3.forward*(s*.44f), c = b+Up*.46f+Vector3.forward*(s*.07f);
                    g.Quad(a,a+w,b+w,b,tone,light);
                    g.Quad(a-Up*.24f,a+w-Up*.24f,a+w,a,tone,light*.55f);
                    g.Quad(b,b+w,c+w,c,tone,light*.68f);
                    g.Quad(c,c+w,c+w-Vector3.right*.055f+Up*.06f,c+Vector3.right*.055f+Up*.06f,tone,light);
                    g.Quad(a,b,c,c-Up*.05f,tone,light*.52f);
                }
            }
            g.Box(-5.4f,0,start+s*6.86f,42.84f,6.1f,s*.18f,0x213340);
            float eave = start - s*.01f;
            Vector3 front = new Vector3(-5.65f,7.23f,eave), back = new Vector3(-5.65f,6.3f,start+7.5f*s);
            Vector3 span = Vector3.right * 43.4f;
            g.Quad(front,back,back+span,front+span,0x4d5c62);
            g.Box(front.x,front.y-.21f,eave,43.4f,.37f,.12f*s,0x233640);
            g.Box(front.x,front.y+.16f,eave,43.4f,.058f,.12f*s,0xaac7cc);
            for (int i = 0; i <= 10; i++)
            {
                Vector3 foot = new Vector3(-5.4f+4.28f*i,0,start + 6.18f*s);
                Vector3 tip = new Vector3(foot.x,7.13f,eave);
                g.Tube(foot,foot+Up*6.48f,.09f,Steel);
                g.Tube(foot+Up*6.38f,tip,.11f,0x9ca7a9);
                g.Tube(foot+Up*5.12f,tip+Vector3.forward*(1.15f*s),.052f,Steel);
                if (i < 10) g.Box(tip.x+.47f,tip.y-.27f,eave+s*.23f,3.43f,.08f,.15f*s,0xfff6d5);
            }
            for (int i=0;i<5;i++)
            {
                Vector3 a = new Vector3(-4.72f+i*8.82f,.7f,start-.2f*s);
                Vector3 step = new Vector3(0,.46f,.86f*s);
                g.Tube(a,a+step*8,.033f,Steel);
                for (int j=0;j<=8;j+=2) g.Tube(a+step*j-Up*.65f,a+step*j,.027f,Steel);
            }
        }

        // Stencilled venue wordmark in local panel coordinates.
        private static void Board(Geometry g, Vector3 centre, Vector3 normal, int index)
        {
            Vector3 right = Vector3.Cross(normal,Up);
            Vector3 origin = centre - right * 1.42f - Up * .211f;
            void Stroke(float x, float y, float u, float v, int paint)
            {
                Vector3 a = origin + right*x + Up*y, b = origin + right*u + Up*v;
                Vector3 side = Vector3.Cross(normal,(b-a).normalized)*.037f;
                g.Quad(a-side,b-side,b+side,a+side,paint);
            }
            int ink = index%3 == 1 ? Accent : White;
            for (int i = 0; i < 7; i++)
            {
                float x = .42f*i;
                void Pen(float a, float b, float c, float d) =>
                    Stroke(x+.3f*a+.06f*b,.42f*b,x+.3f*c+.06f*d,.42f*d,i==6?Accent:ink);
                switch ("PLAYERX"[i])
                {
                    case 'P': case 'R':
                        Pen(0,0,0,1); Pen(0,1,1,1); Pen(1,1,1,.5f); Pen(0,.5f,1,.5f);
                        if (i == 5) Pen(.4f,.5f,1,0);
                        break;
                    case 'L': Pen(0,1,0,0); Pen(0,0,1,0); break;
                    case 'A': Pen(0,0,.42f,1); Pen(.42f,1,.61f,1); Pen(.61f,1,1,0); Pen(.14f,.38f,.86f,.38f); break;
                    case 'Y': Pen(0,1,.5f,.5f); Pen(1,1,.5f,.5f); Pen(.5f,.5f,.5f,0); break;
                    case 'E': Pen(0,0,0,1); Pen(0,0,1,0); Pen(0,.5f,.83f,.5f); Pen(0,1,1,1); break;
                    case 'X': Pen(0,0,1,1); Pen(0,1,1,0); break;
                }
            }
            for (int k = 0; k < 3; k++) Stroke(3.43f+k*.15f,.03f,3.65f+k*.15f,.4f,Accent);
        }
    }
}
