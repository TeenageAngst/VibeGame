"""Stylized 3D studio character builder for VibeGame villagers (Blender 5.3+).

Provides a reusable, Overwatch/Pixar-inspired character architecture:
  - textures.py:  PIL/NumPy painted 1024x1024 UV maps (face, iris, fabrics, leather, hair)
  - mesh_utils.py: Clean quad-loft, curve-strand hair, solidify, and UV helpers
  - base_body.py:  Parameterized stylized female base body & sculpted face (1.75m, A-pose)
  - materials.py:  Cycles PBR studio shaders (SSS skin, cloth sheen, leather, hair, metal)
  - rigging.py:    26-bone rig_spec.py armature + topology-aware weights + Idle/Walk/Talk actions
  - rendering.py:  Calibrated Cycles CPU 3-point hero lighting, turnarounds, and 8-dir sprite sheets
  - tracer.py:     Canonical medieval-fantasy Tracer villager (gold-standard reference character)
"""
