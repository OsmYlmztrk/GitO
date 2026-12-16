import unreal as u
levels=u.get_editor_subsystem(u.LevelEditorSubsystem)
assert levels.load_level('/Game/Maps/MergeLab')
for obj in u.get_editor_subsystem(u.EditorActorSubsystem).get_all_level_actors():
    if isinstance(obj,(u.PointLight,u.SkyLight,u.DirectionalLight)):
        obj.root_component.set_mobility(u.ComponentMobility.MOVABLE)
        if isinstance(obj,u.PointLight):
            obj.light_component.set_intensity(1800)
    if isinstance(obj,u.CameraActor):
        obj.camera_component.set_field_of_view(78.0)
    if isinstance(obj,u.TextRenderActor):
        obj.text_render.set_text_render_color(u.Color(16,22,38,255))
        obj.set_actor_rotation(u.Rotator(0,0,180),False)
assert levels.save_current_level()
u.log("LIGHTS_SAVED")
