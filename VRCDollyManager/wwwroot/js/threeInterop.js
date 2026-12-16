window.ThreeInterop = {
    scene: null,
    camera: null,
    renderer: null,
    gridHelper: null,
    animationId: null,
    rotationAngle: 0,
    orbitRadius: 15,
    target: null,
    viewAspect: 1,
    dragX: null, // Set while the user turns the view
    dollies: [],
    curveObjects: [],

    initScene: function () {
        const canvas = document.getElementById("preview");
        const background = 0x121212;

        this.scene = new THREE.Scene();
        this.scene.background = new THREE.Color(background);
        this.scene.fog = new THREE.Fog(background, 0, 1); // Fades the grid out towards the horizon
        this.camera = new THREE.PerspectiveCamera(75, 1, 0.1, 3000);
        this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true });
        this.target = new THREE.Vector3();
        this.createGrid(100);

        canvas.addEventListener("pointerdown", (event) => {
            this.dragX = event.clientX;
            canvas.setPointerCapture(event.pointerId);
        });
        canvas.addEventListener("pointermove", (event) => {
            if (this.dragX === null) return;
            this.rotationAngle -= (event.clientX - this.dragX) * 0.008;
            this.dragX = event.clientX;
            this.render();
        });
        canvas.addEventListener("lostpointercapture", () => this.dragX = null);

        // The view also changes size with the window
        new ResizeObserver(() => this.layout()).observe(document.getElementById("previewView"));
    },

    layout: function () {
        const canvas = this.renderer.domElement;
        const width = canvas.clientWidth;
        const height = canvas.clientHeight;
        if (!width || !height) return; // Minimized

        const view = document.getElementById("previewView").getBoundingClientRect();
        this.viewAspect = view.width / view.height;
        this.renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
        this.renderer.setSize(width, height, false);
        this.camera.aspect = width / height;
        // Shift the picture so that its middle lands in the middle of the view
        this.camera.setViewOffset(width, height, width / 2 - (view.left + view.width / 2), height * 0.02, width, height);
        this.render();
    },

    render: function () {
        // Step back in a narrow view so that the path still fits across it
        const radius = this.orbitRadius * Math.max(1, 0.95 / this.viewAspect);
        this.camera.position.set(
            Math.sin(this.rotationAngle) * radius,
            this.target.y + radius / 2,
            Math.cos(this.rotationAngle) * radius);
        this.camera.lookAt(this.target);
        this.scene.fog.far = radius * 4;
        this.renderer.render(this.scene, this.camera);
    },

    createGrid: function (size) {
        if (this.gridHelper) {
            this.scene.remove(this.gridHelper);
            this.gridHelper.geometry.dispose();
            this.gridHelper.material.dispose();
        }

        this.gridHelper = new THREE.GridHelper(size, 20, 0x545454, 0x545454);
        this.scene.add(this.gridHelper);
    },

    renderPaths: function (jsonString) {
        const keyframes = JSON.parse(jsonString);
        this.clearScene(); // Remove previous objects before rendering new paths

        // Group keyframes by PathIndex
        const groupedKeyframes = keyframes.reduce((groups, kf) => {
            const pathIndex = kf.pathIndex ?? 0; // Use 0 if PathIndex is missing
            if (!groups[pathIndex]) groups[pathIndex] = [];
            groups[pathIndex].push(kf);
            return groups;
        }, {});

        // Center each path over the middle of the grid
        const centeredPaths = Object.values(groupedKeyframes).map(group => {
            const points = group.map(kf => new THREE.Vector3(kf.position.x, kf.position.y, kf.position.z));
            const center = new THREE.Box3().setFromPoints(points).getCenter(new THREE.Vector3());
            return points.map(p => new THREE.Vector3(p.x - center.x, p.y, p.z - center.z));
        });

        // Frame everything by its overall size, so short and long paths fill the view alike
        const bounds = new THREE.Box3().setFromPoints(centeredPaths.flat());
        const size = bounds.getSize(new THREE.Vector3());
        const maxDim = Math.max(size.x, size.y, size.z, 1);
        this.target = new THREE.Vector3(0, bounds.getCenter(new THREE.Vector3()).y, 0);
        this.orbitRadius = maxDim * 1.5;
        this.createGrid(maxDim * 10);

        const colors = [0x9B54FD, 0xff2614, 0x0C51FF, 0x40f12a, 0xF7CAC9, 0x92A8D1]; // Some random colors for distinction

        // Render each path group
        centeredPaths.forEach((curvePoints, index) => {
            const pathCurve = new THREE.CatmullRomCurve3(curvePoints);

            // Render the path
            const geometry = new THREE.BufferGeometry().setFromPoints(pathCurve.getPoints(100));
            const material = new THREE.LineBasicMaterial({ color: colors[index % colors.length], fog: false });
            const curveObject = new THREE.Line(geometry, material);
            this.scene.add(curveObject);
            this.curveObjects.push(curveObject);

            // Add dolly (moving object) for this path
            const sphereGeometry = new THREE.SphereGeometry(maxDim * 0.03, 32, 32);
            const sphereMaterial = new THREE.MeshBasicMaterial({ color: 0xFFFFFF, fog: false });
            const dolly = new THREE.Mesh(sphereGeometry, sphereMaterial);
            this.scene.add(dolly);
            this.dollies.push({ dolly, pathCurve });
        });

        let t = 0;
        const animateDolly = () => {
            this.animationId = requestAnimationFrame(animateDolly);

            t += 0.002;
            if (t > 1) t = 0;

            this.dollies.forEach(({ dolly, pathCurve }) => {
                const position = pathCurve.getPointAt(t);
                if (position) {
                    dolly.position.set(position.x, position.y, position.z);
                }
            });

            if (this.dragX === null) this.rotationAngle += 0.002;
            this.render();
        };

        animateDolly();
    },

    // Clear the paths and keep the grid
    clearScene: function () {
        cancelAnimationFrame(this.animationId);
        this.curveObjects.forEach(curve => this.scene.remove(curve));
        this.curveObjects = [];
        this.dollies.forEach(({ dolly }) => this.scene.remove(dolly));
        this.dollies = [];
        this.render();
    }
};
