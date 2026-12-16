window.ThreeInterop = {
    scene: null,
    camera: null,
    renderer: null,
    dolly: null,
    curveObject: null,
    pathCurve: null,
    animationId: null,
    gridHelper: null,
    rotationAngle: 0,
    orbitRadius: 0,
    target: null,
    
    dollies: null,
    curvedObjects: null,
    

    // Initialize Three.js Scene with Dynamic Scaling
    initScene: function () {
        if (typeof THREE === "undefined") {
            console.error("Three.js is not loaded!");
            return;
        }

        const canvas = document.getElementById("preview");
        if (!canvas) {
            console.error("Canvas element not found!");
            return;
        }

        // Clean up previous scene if any
        this.disposeScene();

        // Create Three.js Scene
        this.scene = new THREE.Scene();
        this.scene.background = new THREE.Color(0x1E1E1E); // Dark gray background

        this.camera = new THREE.PerspectiveCamera(75, canvas.clientWidth / canvas.clientHeight, 0.1, 3000);
        this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true });

        this.renderer.setSize(canvas.clientWidth, canvas.clientHeight, false);

        // Add lighting
        const light = new THREE.PointLight(0xffffff, 1, 100);
        light.position.set(10, 10, 10);
        this.scene.add(light);

        // Default Grid (Will be resized dynamically)
        this.createGrid(100);

        // Default camera position
        this.camera.position.set(0, 10, 20);
        this.camera.lookAt(new THREE.Vector3(0, 0, 0));

        this.renderer.render(this.scene, this.camera);

        // Ensure only one resize event listener
        window.removeEventListener("resize", this.onWindowResize);
        window.addEventListener("resize", () => this.onWindowResize());
    },

    // Resize Handler
    onWindowResize: function () {
        const canvas = document.getElementById("preview");
        if (!canvas || !this.camera || !this.renderer) return;

        this.camera.aspect = canvas.clientWidth / canvas.clientHeight;
        this.camera.updateProjectionMatrix();
        this.renderer.setSize(canvas.clientWidth, canvas.clientHeight, false);

        this.renderer.render(this.scene, this.camera);
    },

    // Create or Update Grid
    createGrid: function (size) {
        if (this.gridHelper) {
            this.scene.remove(this.gridHelper);
            this.gridHelper.geometry.dispose();
            this.gridHelper.material.dispose();
        }

        this.gridHelper = new THREE.GridHelper(size, 20, 0x444444, 0x444444);
        this.gridHelper.position.y = 0;
        this.scene.add(this.gridHelper);
    },

    // Render Path from Keyframes, Auto Frame & Rotate Around It
    renderPaths: function (jsonString) {
        if (!this.scene) return;

        let keyframes;
        try {
            keyframes = JSON.parse(jsonString);
        } catch (error) {
            console.error("Failed to parse JSON:", error);
            return;
        }

        if (!Array.isArray(keyframes) || keyframes.length === 0) {
            console.error("Keyframes array is empty or not an array.");
            return;
        }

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
        const paths = [];
        this.dollies = [];
        this.curveObjects = [];

        // Render each path group
        centeredPaths.forEach((curvePoints, index) => {
            const pathCurve = new THREE.CatmullRomCurve3(curvePoints);
            paths.push(pathCurve);

            // Render the path
            const geometry = new THREE.BufferGeometry().setFromPoints(pathCurve.getPoints(100));
            const material = new THREE.LineBasicMaterial({ color: colors[index % colors.length] });
            const curveObject = new THREE.Line(geometry, material);
            this.scene.add(curveObject);
            this.curveObjects.push(curveObject);

            // Add dolly (moving object) for this path
            const sphereGeometry = new THREE.SphereGeometry(maxDim * 0.03, 32, 32);
            const sphereMaterial = new THREE.MeshBasicMaterial({ color: 0xFFFFFF });
            const dolly = new THREE.Mesh(sphereGeometry, sphereMaterial);
            this.scene.add(dolly);
            this.dollies.push({ dolly, pathCurve });
        });

        // Ensure only one animation loop
        if (this.animationId) {
            cancelAnimationFrame(this.animationId);
        }

        let t = 0;
        const animateDolly = () => {
            if (!paths.length) return;

            this.animationId = requestAnimationFrame(animateDolly);

            t += 0.002;
            if (t > 1) t = 0;

            this.dollies.forEach(({ dolly, pathCurve }) => {
                const position = pathCurve.getPointAt(t);
                if (position) {
                    dolly.position.set(position.x, position.y, position.z);
                }
            });

            this.rotationAngle += 0.002;
            // Step back in a tall, narrow view so that the path still fits across it
            const radius = this.orbitRadius * Math.max(1, 0.8 / this.camera.aspect);
            this.camera.position.x = Math.sin(this.rotationAngle) * radius;
            this.camera.position.z = Math.cos(this.rotationAngle) * radius;
            this.camera.position.y = this.target.y + radius / 2;
            this.camera.lookAt(this.target);

            this.renderer.render(this.scene, this.camera);
        };

        animateDolly();
    },

    // Clear Path and Dolly (Keep Grid)
    clearScene: function () {
        if (this.animationId) {
            cancelAnimationFrame(this.animationId);
            this.animationId = null;
        }

        if (this.curveObjects) {
            this.curveObjects.forEach(curve => this.scene.remove(curve));
            this.curveObjects = [];
        }
        if (this.dollies) {
            this.dollies.forEach(({ dolly }) => this.scene.remove(dolly));
            this.dollies = [];
        }

        this.renderer.render(this.scene, this.camera);
    },

    // Full scene disposal to prevent memory leaks
    disposeScene: function () {
        if (!this.scene) return;

        this.clearScene();

        if (this.gridHelper) {
            this.scene.remove(this.gridHelper);
            this.gridHelper.geometry.dispose();
            this.gridHelper.material.dispose();
            this.gridHelper = null;
        }

        this.renderer.dispose();
        this.scene = null;
        this.camera = null;
        this.renderer = null;
        this.dollies = null;
        this.curveObjects = null;
    }
};
