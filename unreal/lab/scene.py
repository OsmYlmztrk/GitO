import unreal as u
levels=u.get_editor_subsystem(u.LevelEditorSubsystem)
actors=u.get_editor_subsystem(u.EditorActorSubsystem)
assert levels.new_level('/Game/Maps/MergeLab')
def spawn(cls,x,y,z,label,rotation=(0,0,0)):
    obj=actors.spawn_actor_from_class(cls,u.Vector(x,y,z),u.Rotator(*rotation))
    obj.set_actor_label(label)
    return obj
def shape(mesh,pos,scale,label):
    actor=spawn(u.StaticMeshActor,*pos,label)
    comp=actor.static_mesh_component
    comp.set_static_mesh(u.load_asset('/Engine/BasicShapes/'+mesh))
    actor.set_actor_scale3d(u.Vector(*scale))
    return actor
def title(text,x,y,z,size):
    t=spawn(u.TextRenderActor,x,y,z,text,(0,0,180))
    t.text_render.set_text(text)
    t.text_render.set_horizontal_alignment(u.HorizTextAligment.EHTA_CENTER)
    t.text_render.set_world_size(size)
    return t
shape('Cube',(0,0,-25),(14,19,.5),'Studio floor')
shape('Cube',(420,0,290),(.3,19,6),'Backdrop')
spawn(u.DirectionalLight,-450,-200,520,'Key',(0,-48,30))
spawn(u.SkyLight,0,0,550,'Fill')
spawn(u.PlayerStart,-580,0,115,'Play from here')
title('G I T O    /    M E R G E    L A B',389,0,430,52)
title('UE  5.8      +      GIT  LFS',388,0,356,26)
for i,(name,mesh) in enumerate([('BASE','Cube'),('OURS','Sphere'),('THEIRS','Cone')]):
    y=(i-1)*470
    shape('Cylinder',(75,y,33),(3.1,3.1,.66),name+' stand')
    shape(mesh,(75,y,143),(1.5,1.5,1.5),name+' marker')
    title(name, -86,y,28,30)
    a=spawn(u.PointLight, -85,y,200,name+' light')
    a.light_component.set_light_color([u.LinearColor(.1,.7,1),u.LinearColor(1,.24,.08),u.LinearColor(.12,1,.5)][i])
    a.light_component.set_intensity(4600)
bp=u.EditorAssetLibrary.load_blueprint_class('/Game/GBMFixtures/BP_Fixture')
assert bp
spawn(bp,155,0,280,'BP Fixture - BeginPlay probe')
camera=spawn(u.CameraActor,-1060,0,330,'Lab camera',(0,-8,0))
camera.set_editor_property('auto_activate_for_player',u.AutoReceiveInput.PLAYER0)
assert levels.save_current_level()
u.log('LAB_MAP_SAVED')
