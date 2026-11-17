using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace DesertDrive {
public class DrivingSimulator : MonoBehaviour {
 public Rigidbody vehicle; public Transform wheel, head; public TextMesh display, instructions;
 public Vector3[] checkpoints; public float maxSpeed=40, sensitivity=1; public AudioSource voice;
 public string[] routeInstructions;
 string currentMessage;
 // Road-rules integration hooks (DesertDrive.RoadRules). Existing controls, physics and route logic are unchanged.
 public static System.Func<string> ReportProvider; public static event System.Action RestartListeners;
 public int Score=>score;
 public void ApplyPenalty(int points){if(points<=0)return;score=Mathf.Max(0,score-points);mistakes++;}
 public void SafetyStop(string message){paused=true;vehicle.linearVelocity=Vector3.zero;currentMessage=message;instructions.text=message;}
 float steer, throttle, brake, blink, lastCollision=-10; int indicator, checkpoint, score=100, mistakes; bool running, paused, gripBefore, xBefore,yBefore,aBefore,bBefore; Quaternion neutral; Vector3 start; Quaternion startRotation;
 void Start(){ start=vehicle.position;startRotation=vehicle.rotation; Application.targetFrameRate=72; Say("welcome", "DESERT DRIVE\nA / Enter: start\nRight grip + tilt: steering\nRight trigger: accelerate | Left trigger: brake\nX / Y: indicators | B: pause\nDesktop: WASD, Q/E, Enter, P, R"); }
 void Say(string id,string message){currentMessage=message;instructions.text=message; var clip=Resources.Load<AudioClip>("Voice/"+id);if(clip){voice.Stop();voice.clip=clip;voice.Play();}}
 void RoutePrompt(){if(routeInstructions!=null&&checkpoint<routeInstructions.Length)Say("route"+checkpoint,routeInstructions[checkpoint]);else Say("continue","Continue to the next junction.");}
 void Update(){
  var right=InputDevices.GetDeviceAtXRNode(XRNode.RightHand);var left=InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
  right.TryGetFeatureValue(CommonUsages.trigger,out float rt);left.TryGetFeatureValue(CommonUsages.trigger,out float lt);right.TryGetFeatureValue(CommonUsages.gripButton,out bool grip);right.TryGetFeatureValue(CommonUsages.deviceRotation,out Quaternion rot);
  left.TryGetFeatureValue(CommonUsages.primaryButton,out bool x);left.TryGetFeatureValue(CommonUsages.secondaryButton,out bool y);right.TryGetFeatureValue(CommonUsages.primaryButton,out bool a);right.TryGetFeatureValue(CommonUsages.secondaryButton,out bool b);
  var k=Keyboard.current; a|=k!=null&&k.enterKey.isPressed;b|=k!=null&&k.pKey.isPressed;x|=k!=null&&k.qKey.isPressed;y|=k!=null&&k.eKey.isPressed;
  if(a&&!aBefore&&!running&&checkpoint<checkpoints.Length){running=true;paused=false;RoutePrompt();}if(b&&!bBefore){paused=!paused;if(!paused)instructions.text=currentMessage;}
  if(x&&!xBefore)indicator=indicator==-1?0:-1;if(y&&!yBefore)indicator=indicator==1?0:1;
  xBefore=x;yBefore=y;aBefore=a;bBefore=b;
  if(grip&&!gripBefore)neutral=rot;gripBefore=grip;
  float target=grip?Mathf.Clamp(-Mathf.DeltaAngle(0,(Quaternion.Inverse(neutral)*rot).eulerAngles.z)/35*sensitivity,-1,1):0;
  if(k!=null){if(k.aKey.isPressed)target=-1;if(k.dKey.isPressed)target=1;rt=Mathf.Max(rt,k.wKey.isPressed?1:0);lt=Mathf.Max(lt,k.sKey.isPressed?1:0);if(k.rKey.wasPressedThisFrame)Restart();}
  // Pressing the accelerator (W / right trigger) starts the drive directly; Enter / A still works too.
  if(!running&&!paused&&rt>.1f&&checkpoint<checkpoints.Length){running=true;RoutePrompt();}
  steer=Mathf.MoveTowards(steer,Mathf.Abs(target)<.06f?0:target,Time.deltaTime*3);throttle=running&&!paused?rt:0;brake=running&&!paused?lt:1;
  wheel.localRotation=Quaternion.Euler(0,0,-steer*160);blink+=Time.deltaTime;
  display.text=$"{Vector3.ProjectOnPlane(vehicle.linearVelocity,Vector3.up).magnitude*3.6f:0} km/h   D\n{(indicator==-1&&blink%1<.5f?"<":" ")}    N I S M O    {(indicator==1&&blink%1<.5f?">":" ")}\nSCORE {score}";
  if(paused)instructions.text="PAUSED\nB / P: resume | R: restart";
  if(running&&!paused&&checkpoint<checkpoints.Length&&Vector3.Distance(vehicle.position,checkpoints[checkpoint])<9){checkpoint++;indicator=0;if(checkpoint==checkpoints.Length){running=false;PlayerPrefs.SetInt("LastScore",score);PlayerPrefs.Save();string rules=ReportProvider!=null?ReportProvider():"Practice smooth braking and clear signalling.";Say("complete",$"ROUTE COMPLETE\nScore: {score}/100 | Mistakes: {mistakes}\n{rules}\nR: restart");}else RoutePrompt();}
 }
 void FixedUpdate(){float speed=Vector3.Dot(vehicle.linearVelocity,vehicle.transform.forward);speed=Mathf.MoveTowards(speed,brake>.05f?0:throttle*maxSpeed/3.6f,(brake>.05f?brake*7:throttle>.05f?2.2f:.8f)*Time.fixedDeltaTime);vehicle.linearVelocity=vehicle.transform.forward*speed+Vector3.up*vehicle.linearVelocity.y;vehicle.MoveRotation(vehicle.rotation*Quaternion.Euler(0,steer*SteerSpeed(speed)*2.5f*Time.fixedDeltaTime,0));}
 // Speed-sensitive steering: unchanged below ~43 km/h, progressively calmer above so full lock stays controllable at 120 km/h.
 static float SteerSpeed(float s){float a=Mathf.Abs(s);float e=a<=12?a:12+(a-12)*.35f;return Mathf.Sign(s)*e;}
 public void Restart(){vehicle.position=start;vehicle.rotation=startRotation;vehicle.linearVelocity=Vector3.zero;checkpoint=0;score=100;mistakes=0;running=false;paused=false;RestartListeners?.Invoke();Say("welcome","A / Enter to start a new practice drive.");}
 void OnCollisionEnter(Collision c){if(c.impulse.magnitude>3&&Time.time-lastCollision>3){lastCollision=Time.time;score=Mathf.Max(0,score-5);mistakes++;Say("careful","Collision. Slow down and leave more space.");}}
}
}

