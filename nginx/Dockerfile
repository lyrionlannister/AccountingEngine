FROM nginx:1.27-alpine
COPY nginx/main.conf /etc/nginx/nginx.conf
COPY nginx/nginx.conf /etc/nginx/conf.d/default.conf
USER nginx
EXPOSE 8080
