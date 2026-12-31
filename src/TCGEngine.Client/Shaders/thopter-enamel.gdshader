// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

shader_type spatial;
render_mode cull_back;

// Wing-local metres, measured from each moving hinge. The brass spars are a separate surface.
varying vec2 wing_plane;
uniform vec4 jade : source_color = vec4(0.12, 0.46, 0.44, 1.0);
uniform vec4 rim : source_color = vec4(0.07, 0.20, 0.23, 1.0);
uniform vec4 ivory : source_color = vec4(0.93, 0.88, 0.70, 1.0);

void vertex() {
    wing_plane = VERTEX.xz;
}

void fragment() {
    float span = abs(wing_plane.x) + 0.32 * wing_plane.y;
    float aa = max(fwidth(span) * 0.55, 0.001);
    float seam = smoothstep(0.113 - aa, 0.113 + aa, span);
    float tip = smoothstep(0.146 - aa, 0.146 + aa, span);
    ALBEDO = mix(mix(jade.rgb, rim.rgb, seam), ivory.rgb, tip);
    ROUGHNESS = 0.47;
    METALLIC = 0.0;
}
