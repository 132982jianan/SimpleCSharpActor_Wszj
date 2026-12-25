using System.Collections.Generic;
using cfg;
using SimpleRustActor.HotUpdate.Config;
using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.FSM;
using SimpleRustActor.HotUpdate.Modules.Player;
using SimpleRustActor.HotUpdate.Modules.World;
using SimpleRustActor.HotUpdate.Proto;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SimpleRustActor.HotUpdate.Scene3D
{
    /*
     功能：3D Action MMORPG 场景渲染与实体管理核心：
          - 完整 3D 奇幻主城/原野/跨服环境、多部件 4 职业英雄/怪物/NPC/掉落模型与头顶血条名牌
          - 支持 WASD 移动、鼠标点击地面自动寻路、右键拖拽旋转镜头、滚轮缩放、Space 翻滚与 1~4 快捷键施法
          - 支持走进 3D 发光传送阵自动切图/直连跨服
     */
    public static class MmoSceneManager
    {
        private sealed class RemoteEntityVisual
        {
            public long EntityId;
            public MmoAvatarBuilder.AvatarRig Rig;
            public ObjectFSM Fsm;
        }

        private static GameObject _sceneRoot;
        private static GameObject _previewStageRoot;
        private static MmoAvatarBuilder.AvatarRig _previewHeroRig;
        private static MmoAvatarBuilder.AvatarRig _selfRig;
        private static readonly Dictionary<long, RemoteEntityVisual> RemoteVisuals = new Dictionary<long, RemoteEntityVisual>();
        private static readonly HostFSM LocalHostFsm = new HostFSM();
        private static List<MmoWorldDecorBuilder.PortalTrigger> _portals = new List<MmoWorldDecorBuilder.PortalTrigger>();
        private static Transform _rotatingCenterpiece;

        private static Vector3 _selfPos;
        private static float _selfYaw;
        private static Vector3? _clickMoveTarget;
        private static float _moveSyncTimer;
        private static bool _movingLastFrame;
        private static float _portalCooldown;
        private static float _cameraYawDeg = 0f;
        private static float _cameraDistance = 14f;

        public static Vector3 SelfPosition
        {
            get { return _selfPos; }
        }

        public static float SelfYaw
        {
            get { return _selfYaw; }
        }

        public static HostFSM HostFsm
        {
            get { return LocalHostFsm; }
        }

        public static void LoadRolePreviewStage(int profession, string heroTitle = "")
        {
            UnloadScene();
            UnloadPreviewStage();

            MmoWorldDecorBuilder.SetupFantasyLighting(isCross: false, isSafeZone: true);
            _previewStageRoot = new GameObject("[MmoHeroPreviewStage]");

            // 简洁发光英雄展示台（无遮挡立柱，正面光照清晰展示 4 职业外观）
            GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "HeroPedestal";
            pedestal.transform.SetParent(_previewStageRoot.transform, false);
            pedestal.transform.position = new Vector3(0f, -0.18f, 0f);
            pedestal.transform.localScale = new Vector3(3.2f, 0.18f, 3.2f);
            Renderer pedRenderer = pedestal.GetComponent<Renderer>();
            if (pedRenderer != null && pedRenderer.material != null)
            {
                pedRenderer.material.color = new Color(0.24f, 0.28f, 0.38f);
            }

            string profName = ConfigManager.GetProfession(profession)?.Name ?? "英雄";
            string title = string.IsNullOrEmpty(heroTitle) ? profName : heroTitle;
            _previewHeroRig = MmoAvatarBuilder.CreateHeroAvatar(title, profession, isSelf: true, 1, 100, 100);
            _previewHeroRig.Root.transform.SetParent(_previewStageRoot.transform, false);
            _previewHeroRig.Root.transform.position = Vector3.zero;
            _previewHeroRig.Root.transform.rotation = Quaternion.Euler(0f, 175f, 0f);

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0f, 2.0f, -5.4f);
                cam.transform.LookAt(new Vector3(0f, 1.25f, 0f));
            }
        }

        public static void UnloadPreviewStage()
        {
            if (_previewStageRoot != null)
            {
                Object.Destroy(_previewStageRoot);
                _previewStageRoot = null;
            }
            _previewHeroRig = null;
        }

        public static void LoadMapScene(MapEnterResp enterResp)
        {
            UnloadPreviewStage();
            UnloadScene();

            _sceneRoot = new GameObject($"[MmoScene_{enterResp.MapId}_Line{enterResp.LineId}]");
            MapConfig mapConfig = ConfigManager.GetMap(enterResp.MapId);
            float mapWidth = mapConfig != null ? mapConfig.Width : 100f;
            float mapDepth = mapConfig != null ? mapConfig.Depth : 100f;

            // 1. 构建 3D 奇幻场景地貌、圣殿建筑、光圈与传送阵
            _portals = MmoWorldDecorBuilder.BuildEnvironment(
                _sceneRoot.transform,
                enterResp.MapId,
                mapWidth,
                mapDepth,
                enterResp.IsCross,
                enterResp.IsSafeZone,
                out _rotatingCenterpiece);

            // 2. 构建多部件 3D 职业主角模型
            if (enterResp.Self != null && enterResp.Self.Pos != null)
            {
                _selfPos = new Vector3(enterResp.Self.Pos.X, enterResp.Self.Pos.Y, enterResp.Self.Pos.Z);
                _selfYaw = enterResp.Self.Yaw;
            }
            string selfName = enterResp.Self != null ? enterResp.Self.Name : (PlayerModel.Role?.Name ?? "冒险者");
            int profession = enterResp.Self != null && enterResp.Self.ConfigId > 0 ? enterResp.Self.ConfigId : (PlayerModel.Role?.Profession ?? 1);
            int level = enterResp.Self != null ? enterResp.Self.Level : (PlayerModel.Role?.Level ?? 1);
            int hp = enterResp.Self != null ? enterResp.Self.Hp : 1000;
            int maxHp = enterResp.Self != null ? enterResp.Self.MaxHp : 1000;

            _selfRig = MmoAvatarBuilder.CreateHeroAvatar(selfName, profession, isSelf: true, level, hp, maxHp);
            _selfRig.Root.transform.SetParent(_sceneRoot.transform, false);
            _selfRig.Root.transform.position = _selfPos;
            LocalHostFsm.Reset();
            _portalCooldown = 2.0f;

            // 3. 构建首帧九宫格 AOI 实体（玩家/怪物/NPC/掉落）
            if (enterResp.Entities != null)
            {
                for (int index = 0; index < enterResp.Entities.Count; index++)
                {
                    SpawnOrUpdateEntity(enterResp.Entities[index]);
                }
            }
        }

        public static void SpawnOrUpdateEntity(MapEntityBrief brief)
        {
            if (brief == null || _sceneRoot == null)
            {
                return;
            }
            if (WorldModel.SelfEntityId > 0L && brief.EntityId == WorldModel.SelfEntityId)
            {
                if (_selfRig != null)
                {
                    MmoAvatarBuilder.UpdateHpBar(_selfRig, brief.Hp, brief.MaxHp);
                }
                return;
            }

            Vector3 targetPos = brief.Pos != null
                ? new Vector3(brief.Pos.X, brief.Pos.Y, brief.Pos.Z)
                : Vector3.zero;

            if (!RemoteVisuals.TryGetValue(brief.EntityId, out RemoteEntityVisual visual))
            {
                MmoAvatarBuilder.AvatarRig rig;
                switch ((MapEntityType)brief.EntityType)
                {
                    case MapEntityType.EntityMonster:
                        rig = MmoAvatarBuilder.CreateMonsterAvatar(brief.Name, brief.ConfigId, brief.Level, brief.Hp, brief.MaxHp);
                        break;
                    case MapEntityType.EntityNpc:
                        rig = MmoAvatarBuilder.CreateNpcAvatar(brief.Name);
                        break;
                    case MapEntityType.EntityDrop:
                        rig = MmoAvatarBuilder.CreateDropAvatar(brief.Name);
                        break;
                    default:
                        rig = MmoAvatarBuilder.CreateHeroAvatar(brief.Name, brief.ConfigId > 0 ? brief.ConfigId : 1, isSelf: false, brief.Level, brief.Hp, brief.MaxHp);
                        break;
                }

                rig.Root.transform.SetParent(_sceneRoot.transform, false);
                rig.Root.transform.position = targetPos;
                visual = new RemoteEntityVisual
                {
                    EntityId = brief.EntityId,
                    Rig = rig,
                    Fsm = new ObjectFSM(targetPos, brief.Yaw)
                };
                RemoteVisuals[brief.EntityId] = visual;
            }
            else
            {
                visual.Fsm.SetNetworkTarget(targetPos, brief.Yaw, moving: false);
                MmoAvatarBuilder.UpdateHpBar(visual.Rig, brief.Hp, brief.MaxHp);
            }
        }

        public static void RemoveEntity(long entityId)
        {
            if (RemoteVisuals.TryGetValue(entityId, out RemoteEntityVisual visual))
            {
                if (visual.Rig != null && visual.Rig.Root != null)
                {
                    Object.Destroy(visual.Rig.Root);
                }
                RemoteVisuals.Remove(entityId);
            }
        }

        public static void ApplyRemoteMove(MapMovePush movePush)
        {
            if (movePush == null || movePush.Pos == null) return;
            Vector3 nextPos = new Vector3(movePush.Pos.X, movePush.Pos.Y, movePush.Pos.Z);
            if (movePush.EntityId == WorldModel.SelfEntityId)
            {
                _selfPos = nextPos;
                _selfYaw = movePush.Yaw;
                return;
            }
            if (RemoteVisuals.TryGetValue(movePush.EntityId, out RemoteEntityVisual visual))
            {
                visual.Fsm.SetNetworkTarget(nextPos, movePush.Yaw, movePush.Moving);
            }
        }

        public static void ApplyServerCorrection(Vector3Proto correctedPos, float yaw)
        {
            if (correctedPos == null) return;
            _selfPos = new Vector3(correctedPos.X, correctedPos.Y, correctedPos.Z);
            _selfYaw = yaw;
            _clickMoveTarget = null;
            if (_selfRig != null && _selfRig.Root != null)
            {
                _selfRig.Root.transform.position = _selfPos;
            }
        }

        public static Transform TryGetEntityTransform(long entityId)
        {
            if (entityId == WorldModel.SelfEntityId && _selfRig != null && _selfRig.Root != null)
            {
                return _selfRig.Root.transform;
            }
            if (RemoteVisuals.TryGetValue(entityId, out RemoteEntityVisual visual) && visual.Rig != null && visual.Rig.Root != null)
            {
                return visual.Rig.Root.transform;
            }
            return null;
        }

        public static bool TryGetEntityPosition(long entityId, out Vector3 position)
        {
            Transform tf = TryGetEntityTransform(entityId);
            if (tf != null)
            {
                position = tf.position;
                return true;
            }
            if (WorldModel.Entities.TryGetValue(entityId, out MapEntityBrief brief) && brief.Pos != null)
            {
                position = new Vector3(brief.Pos.X, brief.Pos.Y, brief.Pos.Z);
                return true;
            }
            position = Vector3.zero;
            return false;
        }

        public static void NotifySkillCast(long casterEntityId)
        {
            if (casterEntityId == WorldModel.SelfEntityId && _selfRig != null)
            {
                _selfRig.AttackAnimTimer = 0.35f;
                LocalHostFsm.Transition(HostActionState.Attack);
            }
            else if (RemoteVisuals.TryGetValue(casterEntityId, out RemoteEntityVisual visual) && visual.Rig != null)
            {
                visual.Rig.AttackAnimTimer = 0.35f;
            }
        }

        public static void SetSelfMoveStep(Vector3 direction, float deltaTime, float speedMetersPerSec = 6.5f)
        {
            if (_selfRig == null || LocalHostFsm.IsDead) return;
            if (direction.sqrMagnitude > 0.001f)
            {
                Vector3 normalized = direction.normalized;
                _selfPos += normalized * (speedMetersPerSec * deltaTime);
                _selfYaw = Mathf.Atan2(normalized.x, normalized.z);
                LocalHostFsm.Transition(HostActionState.Move);
                _movingLastFrame = true;

                _moveSyncTimer += deltaTime;
                if (_moveSyncTimer >= GameConst.MoveSyncIntervalSeconds)
                {
                    _moveSyncTimer = 0f;
                    WorldApi.Move(_selfPos.x, _selfPos.y, _selfPos.z, _selfYaw, stopMove: false);
                }
            }
            else if (_movingLastFrame)
            {
                _movingLastFrame = false;
                LocalHostFsm.Transition(HostActionState.Idle);
                WorldApi.Move(_selfPos.x, _selfPos.y, _selfPos.z, _selfYaw, stopMove: true);
            }
        }

        public static void Tick(float deltaTime)
        {
            Camera mainCamera = Camera.main;
            if (_previewStageRoot != null && _previewHeroRig != null && _previewHeroRig.Root != null)
            {
                _previewHeroRig.Root.transform.Rotate(0f, 24f * deltaTime, 0f, Space.World);
                MmoAvatarBuilder.TickRigAnimation(_previewHeroRig, deltaTime, isMoving: false, mainCamera);
                return;
            }
            if (_sceneRoot == null || _selfRig == null) return;

            // 1. 场景装饰旋转动画（圣殿水晶与传送门漩涡）
            if (_rotatingCenterpiece != null)
            {
                _rotatingCenterpiece.Rotate(0f, 38f * deltaTime, 0f, Space.World);
            }
            if (_portalCooldown > 0f)
            {
                _portalCooldown -= deltaTime;
            }
            for (int index = 0; index < _portals.Count; index++)
            {
                MmoWorldDecorBuilder.PortalTrigger portal = _portals[index];
                if (portal.SpinRing != null)
                {
                    portal.SpinRing.Rotate(0f, 0f, 60f * deltaTime);
                }
                if (_portalCooldown <= 0f && Vector3.Distance(_selfPos, portal.Position) < 2.2f)
                {
                    _portalCooldown = 3.0f;
                    _clickMoveTarget = null;
                    WorldApi.ChangeMap(portal.TargetMapId);
                }
            }

            // 2. 鼠标右键拖拽旋转相机、滚轮缩放视距
            if (Input.GetMouseButton(1))
            {
                _cameraYawDeg += Input.GetAxis("Mouse X") * 4.5f;
            }
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f)
            {
                _cameraDistance = Mathf.Clamp(_cameraDistance - scroll * 6f, 7f, 24f);
            }

            // 3. 左键点击地面自动寻路（屏蔽点在 UI 按钮上）
            if (Input.GetMouseButtonDown(0) && mainCamera != null && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit, 180f))
                {
                    _clickMoveTarget = new Vector3(hit.point.x, 0f, hit.point.z);
                }
            }

            // 4. WASD 相机朝向移动（优先级高于点击寻路）
            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");
            bool isMovingNow = false;
            if (Mathf.Abs(horizontal) > 0.01f || Mathf.Abs(vertical) > 0.01f)
            {
                _clickMoveTarget = null;
                Quaternion camRot = Quaternion.Euler(0f, _cameraYawDeg, 0f);
                Vector3 moveDir = camRot * new Vector3(horizontal, 0f, vertical);
                SetSelfMoveStep(moveDir, deltaTime);
                isMovingNow = true;
            }
            else if (_clickMoveTarget.HasValue)
            {
                Vector3 diff = _clickMoveTarget.Value - _selfPos;
                diff.y = 0f;
                if (diff.magnitude > 0.6f)
                {
                    SetSelfMoveStep(diff, deltaTime);
                    isMovingNow = true;
                }
                else
                {
                    _clickMoveTarget = null;
                    SetSelfMoveStep(Vector3.zero, deltaTime);
                }
            }
            else if (_movingLastFrame && !AutoFight.AutoFightController.Enabled)
            {
                SetSelfMoveStep(Vector3.zero, deltaTime);
            }

            // 5. Space 翻滚闪避
            if (Input.GetKeyDown(KeyCode.Space))
            {
                LocalHostFsm.Transition(HostActionState.DodgeRoll);
                WorldApi.DodgeRoll(_selfYaw);
            }

            // 6. 主角位置插值、动作动画与第三人称跟随相机
            _selfRig.Root.transform.position = Vector3.Lerp(_selfRig.Root.transform.position, _selfPos, Mathf.Clamp01(deltaTime * 15f));
            _selfRig.Root.transform.rotation = Quaternion.Euler(0f, _selfYaw * Mathf.Rad2Deg, 0f);
            MmoAvatarBuilder.TickRigAnimation(_selfRig, deltaTime, isMovingNow, mainCamera);
            LocalHostFsm.Tick(deltaTime);

            if (mainCamera != null)
            {
                Quaternion orbit = Quaternion.Euler(0f, _cameraYawDeg, 0f);
                Vector3 camOffset = orbit * new Vector3(0f, _cameraDistance * 0.72f, -_cameraDistance * 0.85f);
                mainCamera.transform.position = Vector3.Lerp(mainCamera.transform.position, _selfPos + camOffset, Mathf.Clamp01(deltaTime * 10f));
                mainCamera.transform.LookAt(_selfPos + Vector3.up * 1.6f);
            }

            // 7. 驱动所有远端实体插值与动画
            foreach (KeyValuePair<long, RemoteEntityVisual> pair in RemoteVisuals)
            {
                RemoteEntityVisual visual = pair.Value;
                visual.Fsm.Tick(deltaTime);
                if (visual.Rig != null && visual.Rig.Root != null)
                {
                    visual.Rig.Root.transform.position = visual.Fsm.CurrentPosition;
                    visual.Rig.Root.transform.rotation = Quaternion.Euler(0f, visual.Fsm.CurrentYaw * Mathf.Rad2Deg, 0f);
                    MmoAvatarBuilder.TickRigAnimation(visual.Rig, deltaTime, visual.Fsm.IsMoving, mainCamera);
                }
            }
        }

        public static void UnloadScene()
        {
            foreach (KeyValuePair<long, RemoteEntityVisual> pair in RemoteVisuals)
            {
                if (pair.Value.Rig != null && pair.Value.Rig.Root != null)
                {
                    Object.Destroy(pair.Value.Rig.Root);
                }
            }
            RemoteVisuals.Clear();
            _portals.Clear();
            _rotatingCenterpiece = null;
            _clickMoveTarget = null;

            if (_selfRig != null && _selfRig.Root != null)
            {
                Object.Destroy(_selfRig.Root);
                _selfRig = null;
            }
            if (_sceneRoot != null)
            {
                Object.Destroy(_sceneRoot);
                _sceneRoot = null;
            }
            _movingLastFrame = false;
            _moveSyncTimer = 0f;
        }
    }
}
