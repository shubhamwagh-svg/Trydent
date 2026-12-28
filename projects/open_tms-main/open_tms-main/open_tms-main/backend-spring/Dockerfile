# Multi-stage Dockerfile to build WAR file and run on Apache Tomcat
FROM maven:3.9.6-eclipse-temurin-17 AS build
WORKDIR /app
COPY pom.xml .
COPY src ./src
RUN mvn clean package -DskipTests

FROM tomcat:10.1-jdk17-temurin
COPY --from=build /app/target/opentms-backend.war /usr/local/tomcat/webapps/opentms-backend.war
EXPOSE 8080
CMD ["catalina.sh", "run"]
