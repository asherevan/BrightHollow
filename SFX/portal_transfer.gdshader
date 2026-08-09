shader_type canvas_item;

// Control variables exposed to our animation system
uniform float warp_intensity : hint_range(0.0, 1.0) = 0.0;
uniform sampler2D screen_texture : hint_screen_texture, filter_nearest;

void fragment() {
    // Center the coordinate space around the middle of the screen (-0.5 to 0.5)
    vec2 uv = SCREEN_UV - 0.5;
    
    // Calculate the distance from the center point
    float dist = length(uv);
    
    // Stretch pixels outward based on how far away they are from the core center
    // As warp_intensity increases, the edges pull outward rapidly
    vec2 warped_uv = uv * (1.0 - (warp_intensity * dist * 1.5));
    
    // Snap back to normal 0.0 -> 1.0 coordinates and read the screen texture
    vec3 color = texture(screen_texture, warped_uv + 0.5).rgb;
    
    // Fade the screen down to black at the tail end of the animation warp strength
    float black_fade = clamp(1.0 - (warp_intensity * 1.5), 0.0, 1.0);
    
    COLOR = vec4(color * black_fade, 1.0);
}