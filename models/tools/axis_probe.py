"""Asymmetric axis/winding probe for the OBJ loader tests (not shipped): blender -b --factory-startup -P models/tools/axis_probe.py
Writes models/tools/fixtures/axis_probe.obj: a 0.2 floor slab, a tall red post at Unity +X (right), a blue nose at
Unity +Z (front) and a yellow cube on top at Unity -X/-Z.  A loader that mirrors X or flips the winding shows it at once."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import qolmodel as q

q.reset()
q.box("slab", (0, 0.1, 0), (0.8, 0.2, 0.8), "Plastic - Grey", bevel=0)
q.box("post_right", (0.3, 0.6, 0), (0.15, 0.8, 0.15), "Plastic - Red", bevel=0)
q.box("nose_front", (0, 0.3, 0.45), (0.2, 0.2, 0.1), "Plastic - Blue", bevel=0)
q.box("cube_back_left", (-0.25, 0.3, -0.25), (0.15, 0.2, 0.15), "Plastic - Yellow", bevel=0)
q.export("axis_probe", {"right": (0.3, 1.0, 0), "front": (0, 0.3, 0.5)}, out_dir=os.path.join(q.TOOLS, "fixtures"))
