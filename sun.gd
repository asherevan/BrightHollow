extends DirectionalLight3D

const DAY_DURATION_SECONDS: float = 20.0 * 60.0

var sun_angle: float = 0.0

func _ready() -> void:
	sun_angle = rotation.x

func _process(delta: float) -> void:
	sun_angle = fposmod(sun_angle + delta * TAU / DAY_DURATION_SECONDS, TAU)
	rotation.x = sun_angle
