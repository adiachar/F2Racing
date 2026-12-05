# video_track.py — step 1 of a walk from a phone video: MediaPipe Pose (heavy) on every frame, the 33 landmarks in the
# image (pixels) with their visibility, and MediaPipe's own 3D estimate (metres, hip-centred), saved as .npz for
# video_walk.py. HEVC / .mov phone clips are converted with ffmpeg first if OpenCV cannot read them.
#   python3 Tools/Anim/video_track.py clip.mp4 out.npz [--model pose_landmarker_heavy.task] [--preview out.mp4]
import sys, os, subprocess, argparse
import numpy as np
import cv2
import mediapipe as mp
from mediapipe.tasks import python as mpt
from mediapipe.tasks.python import vision

MODEL_URL = 'https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_heavy/float16/latest/pose_landmarker_heavy.task'
EDGES = [(11, 12), (11, 13), (13, 15), (12, 14), (14, 16), (11, 23), (12, 24), (23, 24), (23, 25), (25, 27), (27, 29), (29, 31), (27, 31),
         (24, 26), (26, 28), (28, 30), (30, 32), (28, 32), (0, 7), (0, 8)]


def open_video(path):
    cap = cv2.VideoCapture(path)
    ok, _ = cap.read()
    if ok:
        cap.set(cv2.CAP_PROP_POS_FRAMES, 0); return cap, path
    conv = os.path.splitext(path)[0] + '_h264.mp4'
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', path, '-c:v', 'libx264', '-crf', '16', '-an', conv], check=True)
    return cv2.VideoCapture(conv), conv


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('video'); ap.add_argument('out')
    ap.add_argument('--model', default='/tmp/mp/pose_landmarker_heavy.task'); ap.add_argument('--preview')
    ap.add_argument('--rotate', type=int, default=0, help='90 / 180 / 270: turn the frames first (a clip filmed on its side)')
    a = ap.parse_args()
    if not os.path.exists(a.model):
        os.makedirs(os.path.dirname(a.model), exist_ok=True); subprocess.run(['curl', '-s', '-o', a.model, MODEL_URL], check=True)
    cap, src = open_video(a.video)
    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    opts = vision.PoseLandmarkerOptions(base_options=mpt.BaseOptions(model_asset_path=a.model), running_mode=vision.RunningMode.VIDEO,
                                        num_poses=1, min_pose_detection_confidence=0.5, min_tracking_confidence=0.5)
    det = vision.PoseLandmarker.create_from_options(opts)
    img2d = []; vis = []; w3d = []; size = None; writer = None; i = 0
    rot = {90: cv2.ROTATE_90_CLOCKWISE, 180: cv2.ROTATE_180, 270: cv2.ROTATE_90_COUNTERCLOCKWISE}.get(a.rotate)
    while True:
        ok, fr = cap.read()
        if not ok: break
        if rot is not None: fr = cv2.rotate(fr, rot)
        h, w = fr.shape[:2]; size = (w, h)
        res = det.detect_for_video(mp.Image(image_format=mp.ImageFormat.SRGB, data=cv2.cvtColor(fr, cv2.COLOR_BGR2RGB)), int(i * 1000 / fps))
        if res.pose_landmarks:
            L = res.pose_landmarks[0]; Wl = res.pose_world_landmarks[0]
            img2d.append([[p.x * w, p.y * h] for p in L]); vis.append([p.visibility for p in L]); w3d.append([[p.x, p.y, p.z] for p in Wl])
        else:
            img2d.append(np.full((33, 2), np.nan)); vis.append(np.zeros(33)); w3d.append(np.full((33, 3), np.nan))
        if a.preview:
            if writer is None: writer = cv2.VideoWriter(a.preview, cv2.VideoWriter_fourcc(*'mp4v'), fps, size)
            P = np.array(img2d[-1])
            if not np.isnan(P).any():
                for e0, e1 in EDGES: cv2.line(fr, tuple(int(v) for v in P[e0]), tuple(int(v) for v in P[e1]), (0, 255, 255), 3)
            writer.write(fr)
        i += 1
    if writer is not None: writer.release()
    np.savez(a.out, img=np.array(img2d, float), vis=np.array(vis, float), w3d=np.array(w3d, float), fps=fps, size=np.array(size), src=src)
    got = int(np.sum(~np.isnan(np.array(img2d)[:, 0, 0])))
    print('%s: %d frames @%.2f fps, %dx%d, a person in %d' % (os.path.basename(a.video), i, fps, size[0], size[1], got))


if __name__ == '__main__':
    main()
