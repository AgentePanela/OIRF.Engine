#include "Sprite.fxh"

float4 MainPS(SpritePixel input) : COLOR
{
    float alpha = SampleSprite(input).a;
    return float4(input.Light.z * alpha, 0.0, 0.0, alpha);
}

SPRITE_TECHNIQUE_UNLIT(MainPS)
