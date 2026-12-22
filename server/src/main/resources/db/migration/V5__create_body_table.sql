CREATE TABLE body (
    id INTEGER GENERATED ALWAYS AS IDENTITY (START WITH 1000) PRIMARY KEY,
    name TEXT NOT NULL,
    radius DOUBLE PRECISION NOT NULL,
    grav_parameter DOUBLE PRECISION NOT NULL,
    min_orbital_distance DOUBLE PRECISION NOT NULL,
    sphere_of_influence DOUBLE PRECISION NOT NULL,
    UNIQUE (name, radius, grav_parameter, min_orbital_distance, sphere_of_influence)
);
